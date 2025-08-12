using System.Collections.Concurrent;
using System.Diagnostics;
using Npgsql;
using Microsoft.EntityFrameworkCore;
using DbLoadApi.Data;

namespace DbLoadApi.Services;

/// <summary>
/// Background service to monitor database connections periodically.
/// </summary>
public class ConnectionMonitorService : BackgroundService
{
    private readonly ILogger<ConnectionMonitorService> _logger;
    private readonly IConfiguration _configuration;
    private readonly IServiceProvider _serviceProvider;
    private readonly ConcurrentDictionary<DateTime, ConnectionSnapshot> _snapshots = new();
    private const int MaxSnapshots = 100;

    public class ConnectionSnapshot
    {
        public DateTime Timestamp { get; set; }
        public int AppPoolTotal { get; set; }
        public int AppPoolIdle { get; set; }
        public int AppPoolBusy { get; set; }
        public int DatabaseConnections { get; set; }
        public int DatabaseActiveQueries { get; set; }
        public int DatabaseIdleConnections { get; set; }
        public Dictionary<string, int> ConnectionsByState { get; set; } = new();
        public Dictionary<string, int> ConnectionsByApplication { get; set; } = new();
        public bool IsLeaking => DatabaseConnections > AppPoolTotal * 1.5;

        public string LeakSeverity => DatabaseConnections > AppPoolTotal * 10 ? "CRITICAL" :
            DatabaseConnections > AppPoolTotal * 5 ? "HIGH" :
            DatabaseConnections > AppPoolTotal * 2 ? "MEDIUM" : "LOW";
    }

    public ConnectionMonitorService(
        ILogger<ConnectionMonitorService> logger,
        IConfiguration configuration,
        IServiceProvider serviceProvider)
    {
        _logger = logger;
        _configuration = configuration;
        _serviceProvider = serviceProvider;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Connection Monitor Service starting");

        while (!stoppingToken.IsCancellationRequested)
        {
            await DoMonitoring(stoppingToken);
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); // Check every 30 seconds
        }
    }

    private async Task DoMonitoring(CancellationToken cancellationToken)
    {
        try
        {
            var snapshot = await CaptureSnapshot();

            // Store snapshot
            _snapshots[snapshot.Timestamp] = snapshot;

            // Remove old snapshots
            var cutoff = DateTime.UtcNow.AddMinutes(-10);
            var oldKeys = _snapshots.Keys.Where(k => k < cutoff).ToList();
            foreach (var key in oldKeys) _snapshots.TryRemove(key, out _);

            // Log if leak detected
            if (snapshot.IsLeaking)
                _logger.LogWarning(
                    "Connection leak detected! Severity: {Severity}. " +
                    "App Pool: {AppPool}, Database: {DbConnections}",
                    snapshot.LeakSeverity,
                    snapshot.AppPoolTotal,
                    snapshot.DatabaseConnections);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error monitoring connections");
        }
    }

    private async Task<ConnectionSnapshot> CaptureSnapshot()
    {
        var snapshot = new ConnectionSnapshot
        {
            Timestamp = DateTime.UtcNow
        };

        // Note: NpgsqlConnection.GetPoolStatistics() is not available in Npgsql 6.x
        // We'll estimate pool usage from configuration and database stats
        var dbOptions = _configuration.GetSection("Database").Get<Options.DatabaseOptions>()
                        ?? new Options.DatabaseOptions();
        var tuningOptions = _configuration.GetSection("Tunings:default").Get<Options.TuningOptions>()
                            ?? new Options.TuningOptions();

        snapshot.AppPoolTotal = tuningOptions.DbContextPoolSize ?? 128; // Default to 128 if not configured

        // Build connection string from configuration
        var connString = $"Host={dbOptions.Host};Port={dbOptions.Port};Database={dbOptions.Database};" +
                         $"Username={dbOptions.Username};Password={dbOptions.Password}";

        try
        {
            using var conn = new NpgsqlConnection(connString);
            await conn.OpenAsync();

            // Get total connections
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT 
                        COUNT(*) as total,
                        COUNT(*) FILTER (WHERE state = 'active') as active,
                        COUNT(*) FILTER (WHERE state = 'idle') as idle,
                        COUNT(*) FILTER (WHERE state = 'idle in transaction') as idle_in_transaction
                    FROM pg_stat_activity 
                    WHERE datname = current_database()";

                using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    snapshot.DatabaseConnections = reader.GetInt32(0);
                    snapshot.DatabaseActiveQueries = reader.GetInt32(1);
                    snapshot.DatabaseIdleConnections = reader.GetInt32(2);
                    snapshot.ConnectionsByState["idle_in_transaction"] = reader.GetInt32(3);
                }
            }

            // Get connections by application name
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    SELECT application_name, COUNT(*) 
                    FROM pg_stat_activity 
                    WHERE datname = current_database()
                    GROUP BY application_name";

                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    var appName = reader.GetString(0);
                    var count = reader.GetInt32(1);
                    snapshot.ConnectionsByApplication[appName] = count;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error capturing database statistics");
        }

        return snapshot;
    }

    public ConnectionSnapshot? GetLatestSnapshot()
    {
        return _snapshots.Values.OrderByDescending(s => s.Timestamp).FirstOrDefault();
    }

    public List<ConnectionSnapshot> GetRecentSnapshots(int minutes = 5)
    {
        var cutoff = DateTime.UtcNow.AddMinutes(-minutes);
        return _snapshots.Values
            .Where(s => s.Timestamp > cutoff)
            .OrderBy(s => s.Timestamp)
            .ToList();
    }

    public Dictionary<string, object> GetLeakAnalysis()
    {
        var snapshots = GetRecentSnapshots(5);
        if (!snapshots.Any())
            return new Dictionary<string, object>
            {
                ["status"] = "No data available"
            };

        var latest = snapshots.Last();
        var earliest = snapshots.First();

        var connectionGrowthRate = snapshots.Count > 1
            ? (latest.DatabaseConnections - earliest.DatabaseConnections) /
              (latest.Timestamp - earliest.Timestamp).TotalMinutes
            : 0;

        var analysis = new Dictionary<string, object>
        {
            ["currentStatus"] = new
            {
                latest.IsLeaking,
                latest.LeakSeverity,
                latest.DatabaseConnections,
                latest.AppPoolTotal,
                leakRatio = latest.AppPoolTotal > 0 ? (double)latest.DatabaseConnections / latest.AppPoolTotal : 0
            },
            ["trend"] = new
            {
                connectionGrowthPerMinute = Math.Round(connectionGrowthRate, 2),
                projectedConnectionsIn10Min = latest.DatabaseConnections + (int)(connectionGrowthRate * 10),
                timeToExhaustionMinutes = connectionGrowthRate > 0
                    ? (1000 - latest.DatabaseConnections) / connectionGrowthRate
                    : double.PositiveInfinity
            },
            ["recommendations"] = GetRecommendations(latest, connectionGrowthRate)
        };

        return analysis;
    }

    private List<string> GetRecommendations(ConnectionSnapshot snapshot, double growthRate)
    {
        var recommendations = new List<string>();

        if (snapshot.DatabaseConnections > snapshot.AppPoolTotal * 10)
        {
            recommendations.Add("CRITICAL: Severe connection leak detected. Immediate action required.");
            recommendations.Add("Check for: Direct NpgsqlConnection creation without disposal");
            recommendations.Add("Review: Background services and async fire-and-forget operations");
        }
        else if (snapshot.DatabaseConnections > snapshot.AppPoolTotal * 2)
        {
            recommendations.Add("WARNING: Potential connection leak detected");
            recommendations.Add("Check for: DbContext not being disposed properly");
            recommendations.Add("Review: Exception handling that might skip disposal");
        }

        if (growthRate > 10)
        {
            recommendations.Add($"Rapid connection growth detected: {growthRate:F1} connections/minute");
            recommendations.Add("This indicates active leaking - check recent code changes");
        }

        if (snapshot.ConnectionsByState.GetValueOrDefault("idle_in_transaction") > 10)
        {
            recommendations.Add("High number of idle-in-transaction connections detected");
            recommendations.Add("Check for: Uncommitted transactions or missing transaction completion");
        }

        if (snapshot.AppPoolBusy > snapshot.AppPoolTotal * 0.8)
        {
            recommendations.Add("Connection pool near exhaustion");
            recommendations.Add("Consider: Increasing pool size or optimizing query performance");
        }

        return recommendations;
    }
}
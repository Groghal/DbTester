using Microsoft.AspNetCore.Mvc;
using Npgsql;
using DbLoadApi.Options;
using DbLoadApi.Services;

namespace DbLoadApi.Controllers;

/// <summary>
/// Simple monitoring endpoints for database connections.
/// </summary>
[ApiController]
[Route("monitor")]
public class MonitorController : ControllerBase
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<MonitorController> _logger;
    private readonly LoadService _loadService;

    public MonitorController(IConfiguration configuration, ILogger<MonitorController> logger, LoadService loadService)
    {
        _configuration = configuration;
        _logger = logger;
        _loadService = loadService;
    }

    /// <summary>
    /// Get current database connection statistics.
    /// </summary>
    [HttpGet("connections")]
    public async Task<IActionResult> GetConnections([FromQuery] string? target)
    {
        var dbOptions = _configuration.GetSection("Database").Get<DatabaseOptions>()
                        ?? new DatabaseOptions();

        var tuningName = target ?? "default";
        var tuningOptions = _configuration.GetSection($"Tunings:{tuningName}").Get<TuningOptions>()
                            ?? _configuration.GetSection("Tunings:default").Get<TuningOptions>()
                            ?? new TuningOptions();

        var connString = $"Host={dbOptions.Host};Port={dbOptions.Port};Database={dbOptions.Database};" +
                         $"Username={dbOptions.Username};Password={dbOptions.Password}";

        try
        {
            using var conn = new NpgsqlConnection(connString);
            await conn.OpenAsync();

            // Get connection statistics
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT 
                    COUNT(*) as total_connections,
                    COUNT(*) FILTER (WHERE state = 'active') as active_queries,
                    COUNT(*) FILTER (WHERE state = 'idle') as idle_connections,
                    COUNT(*) FILTER (WHERE state = 'idle in transaction') as idle_in_transaction,
                    MAX(EXTRACT(EPOCH FROM (now() - state_change)))::int as longest_idle_seconds
                FROM pg_stat_activity 
                WHERE datname = current_database()";

            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                var poolSize = tuningOptions.DbContextPoolSize ?? 128;
                var totalConnections = reader.GetInt32(0);

                return Ok(new
                {
                    profile = tuningName,
                    timestamp = DateTime.UtcNow,
                    connections = new
                    {
                        total = totalConnections,
                        active = reader.GetInt32(1),
                        idle = reader.GetInt32(2),
                        idleInTransaction = reader.GetInt32(3),
                        longestIdleSeconds = reader.IsDBNull(4) ? 0 : reader.GetInt32(4)
                    },
                    pool = new
                    {
                        configuredSize = poolSize,
                        utilizationPercent = Math.Round((double)totalConnections / poolSize * 100, 2)
                    },
                    health = new
                    {
                        status = totalConnections > poolSize * 2 ? "WARNING" : "OK",
                        isLeaking = totalConnections > poolSize * 1.5,
                        message = totalConnections > poolSize * 2
                            ? $"High connection count ({totalConnections}) vs pool size ({poolSize})"
                            : "Connection count within expected range"
                    }
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get connection statistics");
            return StatusCode(500, new { error = "Failed to retrieve connection statistics", message = ex.Message });
        }

        return Ok(new { error = "No data available" });
    }

    /// <summary>
    /// Get table row counts and sizes in MB.
    /// </summary>
    /// <param name="target">Optional target configuration profile</param>
    [HttpGet("tables")]
    public async Task<IActionResult> GetTableStats([FromQuery] string? target)
    {
        try
        {
            var info = await _loadService.GetDatabaseInfoAsync(target, HttpContext.RequestAborted);

            // The existing method returns raw data, let's enhance it here
            var dbOptions = _configuration.GetSection("Database").Get<DatabaseOptions>()
                            ?? new DatabaseOptions();

            var connString = $"Host={dbOptions.Host};Port={dbOptions.Port};Database={dbOptions.Database};" +
                             $"Username={dbOptions.Username};Password={dbOptions.Password}";

            using var conn = new NpgsqlConnection(connString);
            await conn.OpenAsync();

            // Enhanced query to get more detailed table statistics
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT 
                    schemaname,
                    tablename,
                    n_live_tup as row_count,
                    pg_size_pretty(pg_total_relation_size(schemaname||'.'||tablename)) as total_size,
                    pg_total_relation_size(schemaname||'.'||tablename) as size_bytes,
                    ROUND(pg_total_relation_size(schemaname||'.'||tablename) / 1024.0 / 1024.0, 2) as size_mb,
                    pg_size_pretty(pg_relation_size(schemaname||'.'||tablename)) as table_size,
                    pg_size_pretty(pg_indexes_size(schemaname||'.'||tablename)) as indexes_size
                FROM pg_stat_user_tables
                WHERE schemaname = 'test_schema'
                ORDER BY pg_total_relation_size(schemaname||'.'||tablename) DESC";

            var tables = new List<object>();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                tables.Add(new
                {
                    schema = reader.GetString(0),
                    table = reader.GetString(1),
                    rowCount = reader.GetInt64(2),
                    totalSize = reader.GetString(3),
                    sizeBytes = reader.GetInt64(4),
                    sizeMB = reader.GetDouble(5),
                    tableSize = reader.GetString(6),
                    indexesSize = reader.GetString(7)
                });

            // Get total database size
            cmd.CommandText = @"
                SELECT 
                    pg_database_size(current_database()) as db_size_bytes,
                    pg_size_pretty(pg_database_size(current_database())) as db_size_pretty,
                    ROUND(pg_database_size(current_database()) / 1024.0 / 1024.0, 2) as db_size_mb";

            object? dbStats = null;
            using var dbReader = await cmd.ExecuteReaderAsync();
            if (await dbReader.ReadAsync())
                dbStats = new
                {
                    totalSizeBytes = dbReader.GetInt64(0),
                    totalSize = dbReader.GetString(1),
                    totalSizeMB = dbReader.GetDouble(2)
                };

            // Calculate summary statistics
            var summary = new
            {
                totalTables = tables.Count,
                totalRows = tables.Sum(t => (long)((dynamic)t).rowCount),
                totalSizeMB = tables.Sum(t => (double)((dynamic)t).sizeMB),
                largestTable = tables.FirstOrDefault()
            };

            return Ok(new
            {
                timestamp = DateTime.UtcNow,
                profile = target ?? "default",
                database = dbStats,
                summary,
                tables
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get table statistics");
            return StatusCode(500, new { error = "Failed to retrieve table statistics", message = ex.Message });
        }
    }
}
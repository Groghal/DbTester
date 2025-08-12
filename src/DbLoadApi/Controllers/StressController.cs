using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using DbLoadApi.Data;
using DbLoadApi.Services;
using Npgsql;
using System.Collections.Concurrent;

namespace DbLoadApi.Controllers;

/// <summary>
/// Consolidated stress testing endpoints with profile switching support.
/// Use the 'target' parameter to switch between different database configurations.
/// </summary>
[ApiController]
[Route("stress")]
public class StressController : ControllerBase
{
    private readonly NamedDbContextFactory _factory;
    private readonly ILogger<StressController> _logger;
    private readonly IConfiguration _configuration;
    private readonly IHostApplicationLifetime _lifetime;

    // Track connections for leak testing
    private static readonly ConcurrentBag<object> LeakedResources = new();

    public StressController(
        NamedDbContextFactory factory,
        ILogger<StressController> logger,
        IConfiguration configuration,
        IHostApplicationLifetime lifetime)
    {
        _factory = factory;
        _logger = logger;
        _configuration = configuration;
        _lifetime = lifetime;
    }

    /// <summary>
    /// Execute a stress test pattern with configurable behavior.
    /// This is the main endpoint for JMeter testing.
    /// </summary>
    [HttpPost("execute")]
    public async Task<IActionResult> ExecuteStressTest(
        [FromQuery] string? target,
        [FromQuery] string pattern = "normal",
        [FromQuery] int intensity = 10,
        [FromQuery] int durationMs = 0,
        [FromQuery] bool simulateLeak = false)
    {
        var startTime = DateTime.UtcNow;
        var results = new Dictionary<string, object>();

        try
        {
            switch (pattern.ToLower())
            {
                case "normal":
                    // Standard database operations
                    using (var context = _factory.CreateDbContext(target))
                    {
                        var count = await context.Products.CountAsync();
                        results["productCount"] = count;
                        results["pattern"] = "normal";
                    }

                    break;

                case "leak":
                    // Intentionally leak connections for testing
                    if (simulateLeak)
                    {
                        for (var i = 0; i < intensity; i++)
                        {
                            var context = _factory.CreateDbContext(target);
                            // Intentionally not disposing
                            await context.Products.FirstOrDefaultAsync();
                            LeakedResources.Add(context);
                        }

                        results["leakedContexts"] = intensity;
                    }

                    break;

                case "heavy":
                    // Heavy operations to stress the connection pool
                    var tasks = new List<Task<int>>();
                    for (var i = 0; i < intensity; i++)
                        tasks.Add(Task.Run(async () =>
                        {
                            using var context = _factory.CreateDbContext(target);
                            return await context.Products.CountAsync();
                        }));
                    await Task.WhenAll(tasks);
                    results["completedTasks"] = tasks.Count;
                    break;

                case "long":
                    // Long-running transaction
                    using (var context = _factory.CreateDbContext(target))
                    using (var transaction = await context.Database.BeginTransactionAsync())
                    {
                        await context.Products.CountAsync();
                        if (durationMs > 0) await Task.Delay(durationMs);
                        await transaction.CommitAsync();
                        results["transactionDurationMs"] = durationMs;
                    }

                    break;

                default:
                    return BadRequest(new { error = "Unknown pattern. Use: normal, leak, heavy, or long" });
            }

            results["target"] = target ?? "default";
            results["executionTimeMs"] = (DateTime.UtcNow - startTime).TotalMilliseconds;
            return Ok(results);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Stress test failed for pattern {Pattern}", pattern);
            return StatusCode(500, new
            {
                error = "Stress test failed",
                pattern,
                target = target ?? "default",
                message = ex.Message
            });
        }
    }

    /// <summary>
    /// Get current connection statistics.
    /// </summary>
    [HttpGet("stats")]
    public async Task<IActionResult> GetConnectionStats([FromQuery] string? target)
    {
        var dbOptions = _configuration.GetSection("Database").Get<Options.DatabaseOptions>()
                        ?? new Options.DatabaseOptions();
        var tuningName = target ?? "default";
        var tuningOptions = _configuration.GetSection($"Tunings:{tuningName}").Get<Options.TuningOptions>()
                            ?? _configuration.GetSection("Tunings:default").Get<Options.TuningOptions>()
                            ?? new Options.TuningOptions();

        var connString = $"Host={dbOptions.Host};Port={dbOptions.Port};Database={dbOptions.Database};" +
                         $"Username={dbOptions.Username};Password={dbOptions.Password}";

        var dbConnCount = 0;
        var activeQueries = 0;

        try
        {
            using (var conn = new NpgsqlConnection(connString))
            {
                await conn.OpenAsync();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT 
                        COUNT(*) as total,
                        COUNT(*) FILTER (WHERE state = 'active') as active
                    FROM pg_stat_activity 
                    WHERE datname = current_database()";

                using var reader = await cmd.ExecuteReaderAsync();
                if (await reader.ReadAsync())
                {
                    dbConnCount = reader.GetInt32(0);
                    activeQueries = reader.GetInt32(1);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get database statistics");
        }

        var configuredPoolSize = tuningOptions.DbContextPoolSize ?? 128;
        var isLeaking = dbConnCount > configuredPoolSize * 1.5;

        return Ok(new
        {
            profile = tuningName,
            database = new
            {
                totalConnections = dbConnCount,
                activeQueries,
                host = dbOptions.Host
            },
            pool = new
            {
                configuredSize = configuredPoolSize,
                disablePooling = tuningOptions.DisablePooling,
                newConnectionPerRequest = tuningOptions.NewConnectionPerRequest
            },
            leakDetection = new
            {
                isLeaking,
                leakedResources = LeakedResources.Count,
                severity = isLeaking
                    ? dbConnCount > configuredPoolSize * 10 ? "CRITICAL" :
                    dbConnCount > configuredPoolSize * 5 ? "HIGH" : "MEDIUM"
                    : "NONE"
            }
        });
    }

    /// <summary>
    /// Clean up leaked resources (for testing reset).
    /// </summary>
    [HttpDelete("cleanup")]
    public IActionResult CleanupResources()
    {
        var cleaned = 0;
        while (LeakedResources.TryTake(out var resource))
            if (resource is IDisposable disposable)
                try
                {
                    disposable.Dispose();
                    cleaned++;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error disposing resource");
                }

        // Force garbage collection
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        return Ok(new
        {
            resourcesCleaned = cleaned,
            gcForced = true,
            timestamp = DateTime.UtcNow
        });
    }

    /// <summary>
    /// Trigger application shutdown for testing cleanup behavior.
    /// </summary>
    [HttpPost("shutdown")]
    public IActionResult TriggerShutdown(
        [FromQuery] int delaySeconds = 5,
        [FromQuery] bool graceful = true)
    {
        _logger.LogWarning("Shutdown requested: {Type} in {Delay} seconds",
            graceful ? "Graceful" : "Immediate", delaySeconds);

        Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(delaySeconds));

            if (graceful)
                _lifetime.StopApplication();
            else
                Environment.Exit(1);
        });

        return Ok(new
        {
            message = $"{(graceful ? "Graceful" : "Immediate")} shutdown scheduled",
            delaySeconds,
            timestamp = DateTime.UtcNow
        });
    }
}
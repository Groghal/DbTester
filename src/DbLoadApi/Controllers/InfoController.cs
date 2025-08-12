using System.Runtime.InteropServices;
using DbLoadApi.Options;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DbLoadApi.Controllers;

/// <summary>
/// Setup and environment info.
/// </summary>
[ApiController]
[Route("setup")]
public class InfoController : ControllerBase
{
    /// <summary>
    /// Returns DB host/name, versions, and tunings.
    /// </summary>
    [HttpGet]
    public IActionResult Get([FromServices] DatabaseOptions coreDb,
        [FromServices] Dictionary<string, TuningOptions> tunings)
    {
        string Mask(string? s)
        {
            return string.IsNullOrEmpty(s) ? s ?? string.Empty : new string('*', Math.Max(1, s!.Length - 2)) + s![^2..];
        }

        var efCoreVersion = typeof(DbContext).Assembly.GetName().Version?.ToString();
        var npgsqlVersion = typeof(NpgsqlConnection).Assembly.GetName().Version?.ToString();
        var dotnet = new
        {
            framework = RuntimeInformation.FrameworkDescription,
            environmentVersion = Environment.Version.ToString(),
            osDescription = RuntimeInformation.OSDescription,
            processArch = RuntimeInformation.ProcessArchitecture.ToString()
        };

        var db = new
        {
            host = coreDb.Host,
            port = coreDb.Port,
            database = coreDb.Database,
            username = Mask(coreDb.Username),
            schema = coreDb.Schema
        };

        return Ok(new { db, tunings, versions = new { efCoreVersion, npgsqlVersion, dotnet } });
    }

    /// <summary>
    /// Returns list of available tuning profiles.
    /// </summary>
    [HttpGet("profiles")]
    public IActionResult GetProfiles([FromServices] Dictionary<string, TuningOptions> tunings)
    {
        var profiles = tunings.Select(t => new
        {
            name = t.Key,
            contextFactoryType = t.Value.ContextFactoryType ?? "Standard",
            poolSize = t.Value.DbContextPoolSize,
            disablePooling = t.Value.DisablePooling,
            newConnectionPerRequest = t.Value.NewConnectionPerRequest,
            timeoutSeconds = t.Value.CommandTimeoutSeconds,
            description = GetProfileDescription(t.Key, t.Value)
        });

        return Ok(new
        {
            profiles,
            usage = "Add ?target=profile_name to any endpoint to use a specific profile",
            example = "/db/products/search?target=no-pool"
        });
    }

    private string GetProfileDescription(string name, TuningOptions options)
    {
        return name switch
        {
            "default" => "Standard configuration with connection pooling",
            "pooled-factory" => "Uses PooledDbContextFactory for high performance",
            "factory-pattern" => "Uses IDbContextFactory pattern, new context per request",
            "scoped-pattern" => "Uses scoped lifetime pattern, one context per HTTP request",
            "no-pool" => "Disable all pooling, create new connection per request",
            "small-pool" => "Limited pool size for testing exhaustion",
            "large-pool" => "Very large pool for high concurrency",
            "leak-test" => "Intentionally leak connections for testing",
            "pgbouncer-session" => "Compatible with PgBouncer session pooling",
            "pgbouncer-transaction" => "Compatible with PgBouncer transaction pooling",
            "stress-test" => "High limits with detailed logging for stress testing",
            _ => options.ContextFactoryType switch
            {
                "Pooled" => "Custom pooled factory configuration",
                "Factory" => "Custom factory pattern configuration",
                "Scoped" => "Custom scoped lifetime configuration",
                _ => "Custom configuration"
            }
        };
    }
}
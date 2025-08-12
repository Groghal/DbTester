using System.Collections.Concurrent;
using DbLoadApi.Options;
using Npgsql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace DbLoadApi.Data;

public class NamedDbContextFactory
{
    private readonly ConcurrentDictionary<string, DbContextOptions<AppDbContext>> _optionsByName = new();
    private readonly ConcurrentDictionary<string, IDbContextFactory<AppDbContext>?> _pooledFactoriesByName = new();
    private readonly ConcurrentDictionary<string, IDbContextFactory<AppDbContext>?> _standardFactoriesByName = new();
    private readonly ConcurrentDictionary<string, NpgsqlConnection?> _openConnectionByName = new();
    private readonly DatabaseOptions _databaseOptions;
    private readonly IReadOnlyDictionary<string, TuningOptions> _tunings;
    private readonly IServiceProvider _serviceProvider;

    private readonly ConcurrentDictionary<string, ScopedDbContextProvider> _scopedProvidersByName = new();

    public NamedDbContextFactory(DatabaseOptions databaseOptions, IReadOnlyDictionary<string, TuningOptions> tunings,
        IServiceProvider serviceProvider)
    {
        _databaseOptions = databaseOptions;
        _tunings = tunings;
        _serviceProvider = serviceProvider;

        foreach (var kvp in tunings)
        {
            var factoryType = kvp.Value.ContextFactoryType ?? "Standard";
            var options = BuildOptions(databaseOptions, kvp.Value);

            switch (factoryType)
            {
                case "Pooled":
                    // Create a pooled factory for this profile
                    var pooledFactory = new PooledDbContextFactory<AppDbContext>(options,
                        kvp.Value.DbContextPoolSize ?? 128);
                    _pooledFactoriesByName.TryAdd(kvp.Key, pooledFactory);
                    break;

                case "Factory":
                    // Create a standard factory (IDbContextFactory)
                    var standardFactory = new StandardDbContextFactory(options);
                    _standardFactoriesByName.TryAdd(kvp.Key, standardFactory);
                    break;

                case "Scoped":
                    // Create a scoped provider
                    var scopedProvider = new ScopedDbContextProvider(options);
                    _scopedProvidersByName.TryAdd(kvp.Key, scopedProvider);
                    break;

                default:
                    // Standard - just cache the options
                    _optionsByName.TryAdd(kvp.Key, options);
                    break;
            }

            _openConnectionByName.TryAdd(kvp.Key, null);
        }
    }

    public IEnumerable<string> Names => _tunings.Keys;

    public void BeginScope(string? profileName, string scopeId)
    {
        var key = string.IsNullOrWhiteSpace(profileName) ? "default" : profileName!;
        if (_scopedProvidersByName.TryGetValue(key, out var provider)) provider.BeginScope(scopeId);
    }

    public void EndScope(string? profileName, string scopeId)
    {
        var key = string.IsNullOrWhiteSpace(profileName) ? "default" : profileName!;
        if (_scopedProvidersByName.TryGetValue(key, out var provider)) provider.EndScope();
    }

    public AppDbContext CreateDbContext(string? name)
    {
        var key = string.IsNullOrWhiteSpace(name) ? "default" : name!;
        if (!_tunings.TryGetValue(key, out var tune))
            tune = _tunings["default"];

        var factoryType = tune.ContextFactoryType ?? "Standard";

        // Use PooledDbContextFactory if configured
        if (factoryType == "Pooled" && _pooledFactoriesByName.TryGetValue(key, out var pooledFactory) &&
            pooledFactory != null) return pooledFactory.CreateDbContext();

        // Use IDbContextFactory if configured
        if (factoryType == "Factory" && _standardFactoriesByName.TryGetValue(key, out var standardFactory) &&
            standardFactory != null) return standardFactory.CreateDbContext();

        // Use Scoped provider if configured
        if (factoryType == "Scoped" && _scopedProvidersByName.TryGetValue(key, out var scopedProvider))
            // For scoped, we simulate HTTP request scope using AsyncLocal
            // In a real app, this would be managed by DI container
            return scopedProvider.GetOrCreateContext();

        // Keep a persistent, open connection
        if (tune.KeepConnectionsOpen == true)
        {
            var existing = _openConnectionByName[key];
            if (existing == null || existing.State != System.Data.ConnectionState.Open)
            {
                existing?.Dispose();
                var connStr = BuildConnectionString(_databaseOptions, tune);
                existing = new NpgsqlConnection(connStr);
                existing.Open();
                _openConnectionByName[key] = existing;
            }

            var opts = BuildOptions(_databaseOptions, tune, existing);
            return new OwnedConnectionAppDbContext(opts, existing, false);
        }

        // New connection per request
        if (tune.NewConnectionPerRequest == true)
        {
            var connStr = BuildConnectionString(_databaseOptions, tune);
            var conn = new NpgsqlConnection(connStr);
            var opts = BuildOptions(_databaseOptions, tune, conn);
            var owns = !(tune.DoNotDisposeConnections ?? false);
            return new OwnedConnectionAppDbContext(opts, conn, owns);
        }

        // Default: reuse options (may use pooling based on tune.DisablePooling)
        if (!_optionsByName.TryGetValue(key, out var options))
        {
            options = BuildOptions(_databaseOptions, tune);
            _optionsByName[key] = options;
        }

        return new AppDbContext(options);
    }

    private static string BuildConnectionString(DatabaseOptions dbOptions, TuningOptions tune)
    {
        var pooling = tune.DisablePooling ?? false ? "Pooling=false;" : string.Empty;
        // Always set search path to test_schema
        var schema = !string.IsNullOrWhiteSpace(dbOptions.Schema) ? dbOptions.Schema : "test_schema";
        var searchPath = $"Search Path={schema},public;";
        return
            $"Host={dbOptions.Host};Port={dbOptions.Port};Database={dbOptions.Database};Username={dbOptions.Username};Password={dbOptions.Password};{searchPath}{pooling}";
    }

    private static DbContextOptions<AppDbContext> BuildOptions(DatabaseOptions dbOptions, TuningOptions tune)
    {
        var conn = BuildConnectionString(dbOptions, tune);
        var builder = new DbContextOptionsBuilder<AppDbContext>();
        builder.UseNpgsql(conn, npgsql =>
        {
            npgsql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(2), null);
            if (tune.CommandTimeoutSeconds is int s && s > 0)
                npgsql.CommandTimeout(s);
            if (!string.IsNullOrWhiteSpace(dbOptions.Schema))
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", dbOptions.Schema);
        });
        builder.EnableSensitiveDataLogging(tune.SensitiveDataLogging ?? false);
        builder.EnableDetailedErrors(tune.DetailedErrors ?? false);
        return builder.Options;
    }

    private static DbContextOptions<AppDbContext> BuildOptions(DatabaseOptions dbOptions, TuningOptions tune,
        NpgsqlConnection connection)
    {
        var builder = new DbContextOptionsBuilder<AppDbContext>();
        builder.UseNpgsql(connection, npgsql =>
        {
            npgsql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(2), null);
            if (tune.CommandTimeoutSeconds is int s && s > 0)
                npgsql.CommandTimeout(s);
            if (!string.IsNullOrWhiteSpace(dbOptions.Schema))
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", dbOptions.Schema);
        });
        builder.EnableSensitiveDataLogging(tune.SensitiveDataLogging ?? false);
        builder.EnableDetailedErrors(tune.DetailedErrors ?? false);
        return builder.Options;
    }
}
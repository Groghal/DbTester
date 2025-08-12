using DbLoadApi.Data;
using DbLoadApi.Models;
using Prometheus;
using Microsoft.EntityFrameworkCore;
using DbLoadApi.Options;
using DbLoadApi.Services;
using System.Runtime.InteropServices;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "DbLoad API",
        Version = "v1",
        Description = "Endpoints for EF Core PostgreSQL load testing"
    });
    var xml = Path.Combine(AppContext.BaseDirectory, typeof(Program).Assembly.GetName().Name + ".xml");
    if (File.Exists(xml)) options.IncludeXmlComments(xml);
});
builder.Services.AddHealthChecks();
builder.Services.AddRouting();
builder.Services.AddControllers();

var coreDb = builder.Configuration.GetSection("Database").Get<DatabaseOptions>() ?? new DatabaseOptions();
var tunings = builder.Configuration.GetSection("Tunings").Get<Dictionary<string, TuningOptions>>() ??
              new Dictionary<string, TuningOptions>(StringComparer.OrdinalIgnoreCase)
              {
                  ["default"] = new()
              };

// Register factory with core db and named tunings
builder.Services.AddSingleton(coreDb);
builder.Services.AddSingleton(tunings);
builder.Services.AddSingleton<NamedDbContextFactory>(sp =>
    new NamedDbContextFactory(coreDb, tunings, sp));
builder.Services.AddScoped<LoadService>();
builder.Services.AddSingleton<BackgroundJobService>();
builder.Services.AddHostedService<ConnectionMonitorService>();

// We don't register AppDbContext directly since we use NamedDbContextFactory
// But we need a way to create a context for migrations
// This will be handled by creating a design-time factory

// Configure graceful shutdown timeout
builder.Host.ConfigureHostOptions(options =>
{
    options.ShutdownTimeout = TimeSpan.FromSeconds(30); // Give 30 seconds for graceful shutdown
});

// Configure Kestrel for graceful shutdown
builder.WebHost.ConfigureKestrel(options =>
{
    options.AllowSynchronousIO = true; // Some operations might need this
});

var app = builder.Build();

// Add graceful shutdown handling
var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
lifetime.ApplicationStopping.Register(() =>
{
    var logger = app.Services.GetRequiredService<ILogger<Program>>();
    logger.LogWarning("Application is shutting down. Cleaning up connections...");

    // Clear all connection pools
    try
    {
        NpgsqlConnection.ClearAllPools();
        logger.LogInformation("Connection pools cleared during shutdown");
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error clearing connection pools during shutdown");
    }
});

app.UseSwagger();
app.UseSwaggerUI(c => { c.SwaggerEndpoint("/swagger/v1/swagger.json", "DbLoad API v1"); });

// Add scoped context middleware for proper scope management
app.UseMiddleware<DbLoadApi.Middleware.ScopedContextMiddleware>();

// Prometheus metrics
app.UseHttpMetrics();

app.MapHealthChecks("/health/readiness");
app.MapHealthChecks("/health/liveness");
app.MapHealthChecks("/health/startup");

// Ensure database exists and run migrations
using (var scope = app.Services.CreateScope())
{
    // Ensure the schema exists before running migrations
    var schemaName = !string.IsNullOrWhiteSpace(coreDb.Schema) ? coreDb.Schema : "test_schema";
    var connectionString = $"Host={coreDb.Host};Port={coreDb.Port};Database={coreDb.Database};Username={coreDb.Username};Password={coreDb.Password}";
    
    using (var conn = new NpgsqlConnection(connectionString))
    {
        conn.Open();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = $"CREATE SCHEMA IF NOT EXISTS {schemaName}";
            cmd.ExecuteNonQuery();
        }
    }

    // Create a temporary DbContext just for migrations
    var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
    optionsBuilder.UseNpgsql($"{connectionString};Search Path={schemaName},public", npgsql =>
    {
        npgsql.MigrationsHistoryTable("__EFMigrationsHistory", schemaName);
    });
    
    using var migrationContext = new AppDbContext(optionsBuilder.Options);
    await migrationContext.Database.MigrateAsync();
}

// Map attribute-based controllers
app.MapControllers();
app.Run();
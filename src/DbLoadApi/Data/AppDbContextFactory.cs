using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using DbLoadApi.Options;

namespace DbLoadApi.Data;

/// <summary>
/// Design-time factory for EF Core migrations.
/// This is used by EF Core tools to create a DbContext instance for migrations.
/// </summary>
public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        // Build configuration
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        // Get database options
        var dbOptions = configuration.GetSection("Database").Get<DatabaseOptions>() 
            ?? new DatabaseOptions();

        // Build connection string
        var connectionString = $"Host={dbOptions.Host};Port={dbOptions.Port};Database={dbOptions.Database};" +
                             $"Username={dbOptions.Username};Password={dbOptions.Password};" +
                             $"Search Path={dbOptions.Schema ?? "test_schema"},public";

        // Configure DbContext
        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", dbOptions.Schema ?? "test_schema");
            npgsql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(2), null);
        });

        return new AppDbContext(optionsBuilder.Options);
    }
}
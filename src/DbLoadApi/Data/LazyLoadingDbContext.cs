using Microsoft.EntityFrameworkCore;

namespace DbLoadApi.Data;

/// <summary>
/// DbContext with lazy loading proxies enabled.
/// Useful for testing N+1 query issues and lazy loading impact.
/// </summary>
public class LazyLoadingDbContext : AppDbContext
{
    public LazyLoadingDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
        // Enable lazy loading
        ChangeTracker.LazyLoadingEnabled = true;
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);

        // Note: In real implementation, you'd need to add proxies package
        // and call optionsBuilder.UseLazyLoadingProxies()
    }
}
using Microsoft.EntityFrameworkCore;

namespace DbLoadApi.Data;

/// <summary>
/// Standard IDbContextFactory implementation that creates new contexts on demand.
/// No pooling, each CreateDbContext call returns a new instance.
/// </summary>
public class StandardDbContextFactory : IDbContextFactory<AppDbContext>
{
    private readonly DbContextOptions<AppDbContext> _options;

    public StandardDbContextFactory(DbContextOptions<AppDbContext> options)
    {
        _options = options;
    }

    public AppDbContext CreateDbContext()
    {
        return new AppDbContext(_options);
    }
}
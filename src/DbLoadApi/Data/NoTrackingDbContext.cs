using Microsoft.EntityFrameworkCore;

namespace DbLoadApi.Data;

/// <summary>
/// DbContext that defaults to NoTracking for all queries.
/// Useful for read-heavy scenarios where change tracking isn't needed.
/// </summary>
public class NoTrackingDbContext : AppDbContext
{
    public NoTrackingDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
        // Set default query tracking behavior to NoTracking
        ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;

        // Disable auto-detect changes for better performance
        ChangeTracker.AutoDetectChangesEnabled = false;
    }
}
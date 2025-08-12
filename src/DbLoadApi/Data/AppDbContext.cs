using DbLoadApi.Models;
using Microsoft.EntityFrameworkCore;

namespace DbLoadApi.Data;

public class AppDbContext : DbContext
{
    // Schema is always test_schema, configured via OnModelCreating
    private const string Schema = "test_schema";

    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Product> Products => Set<Product>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderLine> OrderLines => Set<OrderLine>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Always use test_schema
        modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.HasPostgresExtension("uuid-ossp");

        modelBuilder.Entity<Product>(b =>
        {
            b.ToTable("Products", Schema);
            b.HasKey(p => p.Id);
            b.Property(p => p.Sku).IsRequired().HasMaxLength(32);
            b.Property(p => p.Name).IsRequired().HasMaxLength(256);
            b.Property(p => p.Price).HasColumnType("numeric(18,2)");
            b.HasIndex(p => p.Sku).IsUnique();
            b.HasIndex(p => p.Name);
            b.HasIndex(p => p.CreatedAt);
        });

        modelBuilder.Entity<Customer>(b =>
        {
            b.ToTable("Customers", Schema);
            b.HasKey(c => c.Id);
            b.Property(c => c.Email).IsRequired().HasMaxLength(256);
            b.Property(c => c.Name).IsRequired().HasMaxLength(256);
            b.HasIndex(c => c.Email).IsUnique();
            b.HasIndex(c => c.CreatedAt);
        });

        modelBuilder.Entity<Order>(b =>
        {
            b.ToTable("Orders", Schema);
            b.HasKey(o => o.Id);
            b.Property(o => o.Total).HasColumnType("numeric(18,2)");
            b.HasOne(o => o.Customer).WithMany().HasForeignKey(o => o.CustomerId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(o => o.Lines).WithOne(l => l.Order).HasForeignKey(l => l.OrderId);
            b.HasIndex(o => o.CreatedAt);
        });

        modelBuilder.Entity<OrderLine>(b =>
        {
            b.ToTable("OrderLines", Schema);
            b.HasKey(ol => ol.Id);
            b.HasOne(ol => ol.Product).WithMany().HasForeignKey(ol => ol.ProductId).OnDelete(DeleteBehavior.Restrict);
            b.Property(ol => ol.UnitPrice).HasColumnType("numeric(18,2)");
            b.HasIndex(ol => ol.OrderId);
        });
    }
}
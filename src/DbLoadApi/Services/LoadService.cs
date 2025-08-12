using DbLoadApi.Data;
using DbLoadApi.Models;
using Microsoft.EntityFrameworkCore;

namespace DbLoadApi.Services;

public class LoadService
{
    private readonly NamedDbContextFactory _factory;

    public LoadService(NamedDbContextFactory factory)
    {
        _factory = factory;
    }

    public async Task<(int products, int customers, int orders, int lines)> SeedAsync(string? target, int productCount,
        int customerCount, int payloadKb, int? randomSeed, int ordersPerCustomer, int linesPerOrder,
        CancellationToken ct)
    {
        using var db = _factory.CreateDbContext(target);
        var random = randomSeed.HasValue ? new Random(randomSeed.Value) : Random.Shared;

        var products = new List<Product>(productCount);
        for (var i = 0; i < productCount; i++)
        {
            var payload = payloadKb > 0 ? new byte[payloadKb * 1024] : Array.Empty<byte>();
            if (payload.Length > 0) random.NextBytes(payload);
            products.Add(new Product
            {
                Sku = $"SKU-{Guid.NewGuid():N}".Substring(0, 16),
                Name = $"Product {i}",
                Price = (decimal)Math.Round(random.NextDouble() * 1000, 2),
                CreatedAt = DateTime.UtcNow,
                Payload = payload
            });
        }

        await db.Products.AddRangeAsync(products, ct);
        await db.SaveChangesAsync(ct);

        var customers = new List<Customer>(customerCount);
        for (var i = 0; i < customerCount; i++)
            customers.Add(new Customer
            {
                Email = $"user{i}@example.com",
                Name = $"Customer {i}",
                CreatedAt = DateTime.UtcNow
            });
        await db.Customers.AddRangeAsync(customers, ct);
        await db.SaveChangesAsync(ct);

        var totalOrders = 0;
        var totalLines = 0;
        if (ordersPerCustomer > 0 && linesPerOrder > 0 && customers.Count > 0 && products.Count > 0)
            foreach (var customer in customers)
                for (var o = 0; o < ordersPerCustomer; o++)
                {
                    var order = new Order
                    {
                        CustomerId = customer.Id,
                        CreatedAt = DateTime.UtcNow
                    };
                    db.Orders.Add(order);
                    await db.SaveChangesAsync(ct);
                    totalOrders++;

                    var total = 0m;
                    for (var l = 0; l < linesPerOrder; l++)
                    {
                        var product = products[random.Next(products.Count)];
                        var qty = random.Next(1, 5);
                        var line = new OrderLine
                        {
                            OrderId = order.Id,
                            ProductId = product.Id,
                            Quantity = qty,
                            UnitPrice = product.Price
                        };
                        total += product.Price * qty;
                        db.OrderLines.Add(line);
                        totalLines++;
                    }

                    order.Total = total;
                    await db.SaveChangesAsync(ct);
                }

        return (products.Count, customers.Count, totalOrders, totalLines);
    }

    public async Task<Product?> GetProductAsync(string? target, int id, bool tracking, bool useCompiled,
        CancellationToken ct)
    {
        using var db = _factory.CreateDbContext(target);
        if (useCompiled)
            return tracking
                ? await CompiledQueries.GetProductByIdTracking(db, id, ct)
                : await CompiledQueries.GetProductByIdNoTracking(db, id, ct);
        var query = db.Products.AsQueryable();
        if (!tracking) query = query.AsNoTracking();
        return await query.FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    public async Task<List<object>> SearchProductsAsync(string? target, string? name, int page, int pageSize,
        bool asNoTracking, CancellationToken ct)
    {
        using var db = _factory.CreateDbContext(target);
        var query = db.Products.AsQueryable();
        if (asNoTracking) query = query.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(name)) query = query.Where(p => EF.Functions.ILike(p.Name, $"%{name}%"));
        var results = await query
            .OrderBy(p => p.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new { p.Id, p.Sku, p.Name, p.Price, p.CreatedAt })
            .ToListAsync(ct);
        return results.Cast<object>().ToList();
    }

    public async Task<int> InsertProductsBatchAsync(string? target, int count, int payloadKb, int batchSize,
        int saveEveryN, CancellationToken ct)
    {
        using var db = _factory.CreateDbContext(target);
        var bytes = Math.Max(0, payloadKb) * 1024;
        var batch = Math.Max(1, batchSize);
        var saveInterval = Math.Max(1, saveEveryN);
        var rnd = Random.Shared;

        var toInsert = new List<Product>(batch);
        var inserted = 0;
        for (var i = 0; i < count; i++)
        {
            var payload = bytes > 0 ? new byte[bytes] : Array.Empty<byte>();
            if (payload.Length > 0) rnd.NextBytes(payload);
            toInsert.Add(new Product
            {
                Sku = $"SKU-{Guid.NewGuid():N}".Substring(0, 16),
                Name = $"Batch Product {Guid.NewGuid():N}".Substring(0, 20),
                Price = (decimal)Math.Round(rnd.NextDouble() * 1000, 2),
                CreatedAt = DateTime.UtcNow,
                Payload = payload
            });

            if (toInsert.Count >= batch)
            {
                await db.Products.AddRangeAsync(toInsert, ct);
                if ((i + 1) % saveInterval == 0 || i + 1 == count) await db.SaveChangesAsync(ct);
                inserted += toInsert.Count;
                toInsert.Clear();
            }
        }

        if (toInsert.Count > 0)
        {
            await db.Products.AddRangeAsync(toInsert, ct);
            await db.SaveChangesAsync(ct);
            inserted += toInsert.Count;
        }

        return inserted;
    }

    public async Task<int> UpdateRandomProductsAsync(string? target, int count, int batchSize, int saveEveryN,
        CancellationToken ct)
    {
        using var db = _factory.CreateDbContext(target);
        var total = await db.Products.CountAsync(ct);
        if (total == 0) return 0;
        var rnd = Random.Shared;
        var batch = Math.Max(1, batchSize);
        var saveInterval = Math.Max(1, saveEveryN);

        var updated = 0;
        var buffer = new List<Product>(batch);
        for (var i = 0; i < count; i++)
        {
            var id = rnd.Next(1, Math.Max(2, total + 1));
            var product = await db.Products.FirstOrDefaultAsync(p => p.Id == id, ct);
            if (product != null)
            {
                product.Price = (decimal)Math.Round(rnd.NextDouble() * 1000, 2);
                product.CreatedAt = DateTime.UtcNow;
                buffer.Add(product);
                updated++;
            }

            if (buffer.Count >= batch)
            {
                if ((i + 1) % saveInterval == 0 || i + 1 == count) await db.SaveChangesAsync(ct);
                buffer.Clear();
            }
        }

        if (buffer.Count > 0) await db.SaveChangesAsync(ct);
        return updated;
    }

    public async Task<object> GetDatabaseInfoAsync(string? target, CancellationToken ct)
    {
        using var db = _factory.CreateDbContext(target);
        var products = await db.Products.CountAsync(ct);
        var customers = await db.Customers.CountAsync(ct);
        var orders = await db.Orders.CountAsync(ct);
        var lines = await db.OrderLines.CountAsync(ct);

        // Estimated table size via PostgreSQL catalog (requires raw SQL)
        var sizeQuery =
            @"select relname as table, pg_total_relation_size(relid) as bytes from pg_catalog.pg_statio_user_tables";
        var sizes = new List<object>();
        await using (var cmd = db.Database.GetDbConnection().CreateCommand())
        {
            cmd.CommandText = sizeQuery;
            if (cmd.Connection!.State != System.Data.ConnectionState.Open)
                await cmd.Connection.OpenAsync(ct);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var table = reader.GetString(0);
                var bytes = reader.GetInt64(1);
                sizes.Add(new { table, bytes });
            }
        }

        return new { counts = new { products, customers, orders, orderLines = lines }, sizes };
    }
}
using DbLoadApi.Models;
using Microsoft.EntityFrameworkCore;

namespace DbLoadApi.Data;

public static class CompiledQueries
{
    private static readonly Func<AppDbContext, int, IAsyncEnumerable<Product>> _getProductByIdNoTracking =
        EF.CompileAsyncQuery((AppDbContext ctx, int id) =>
            ctx.Products.AsNoTracking().Where(p => p.Id == id));

    private static readonly Func<AppDbContext, int, IAsyncEnumerable<Product>> _getProductByIdTracking =
        EF.CompileAsyncQuery((AppDbContext ctx, int id) =>
            ctx.Products.Where(p => p.Id == id));

    public static async Task<Product?> GetProductByIdNoTracking(AppDbContext db, int id, CancellationToken ct)
    {
        await foreach (var p in _getProductByIdNoTracking(db, id).WithCancellation(ct)) return p;
        return null;
    }

    public static async Task<Product?> GetProductByIdTracking(AppDbContext db, int id, CancellationToken ct)
    {
        await foreach (var p in _getProductByIdTracking(db, id).WithCancellation(ct)) return p;
        return null;
    }
}
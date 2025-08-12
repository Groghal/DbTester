using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;

namespace DbLoadApi.Data;

/// <summary>
/// Provides scoped DbContext instances - one per logical scope (e.g., HTTP request).
/// Simulates the behavior of dependency injection scoped lifetime.
/// </summary>
public class ScopedDbContextProvider
{
    private readonly AsyncLocal<string> _scopeId = new();
    private readonly ConcurrentDictionary<string, AppDbContext> _scopedContexts = new();
    private readonly DbContextOptions<AppDbContext> _options;

    public ScopedDbContextProvider(DbContextOptions<AppDbContext> options)
    {
        _options = options;
    }

    public string CurrentScopeId => _scopeId.Value ?? Guid.NewGuid().ToString();

    public void BeginScope(string? scopeId = null)
    {
        _scopeId.Value = scopeId ?? Guid.NewGuid().ToString();
    }

    public void EndScope()
    {
        if (_scopeId.Value != null && _scopedContexts.TryRemove(_scopeId.Value, out var context)) context?.Dispose();
        _scopeId.Value = null!;
    }

    public AppDbContext GetOrCreateContext()
    {
        var scopeId = CurrentScopeId;
        return _scopedContexts.GetOrAdd(scopeId, _ => new AppDbContext(_options));
    }

    public void ClearAllScopes()
    {
        foreach (var context in _scopedContexts.Values) context?.Dispose();
        _scopedContexts.Clear();
    }
}
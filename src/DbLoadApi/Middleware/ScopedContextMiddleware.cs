using DbLoadApi.Data;

namespace DbLoadApi.Middleware;

/// <summary>
/// Middleware to manage scoped DbContext lifecycle.
/// Creates a new scope at the beginning of each request and cleans up at the end.
/// </summary>
public class ScopedContextMiddleware
{
    private readonly RequestDelegate _next;
    private readonly NamedDbContextFactory _contextFactory;

    public ScopedContextMiddleware(RequestDelegate next, NamedDbContextFactory contextFactory)
    {
        _next = next;
        _contextFactory = contextFactory;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Get the target parameter to determine which profile to use
        var target = context.Request.Query["target"].FirstOrDefault();

        // Begin a new scope for this request
        var scopeId = Guid.NewGuid().ToString();
        _contextFactory.BeginScope(target, scopeId);

        try
        {
            await _next(context);
        }
        finally
        {
            // End the scope and clean up
            _contextFactory.EndScope(target, scopeId);
        }
    }
}
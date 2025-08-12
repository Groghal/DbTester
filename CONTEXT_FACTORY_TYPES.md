# DbContext Factory Types Configuration

DbTester supports different DbContext factory patterns to test various Entity Framework Core configurations and their impact on performance and resource usage.

## Available Context Factory Types

### 1. Standard (Default)
```json
"ContextFactoryType": "Standard"
```
- Uses standard `new AppDbContext(options)` creation
- Options are cached and reused per profile
- Connection pooling controlled by Npgsql
- Best for: General purpose testing

### 2. Pooled (PooledDbContextFactory)
```json
"ContextFactoryType": "Pooled"
```
- Uses `PooledDbContextFactory<AppDbContext>`
- Maintains a pool of DbContext instances
- Resets and reuses contexts instead of creating new ones
- Significantly reduces allocation overhead
- Best for: High-throughput scenarios with many short-lived contexts

### 3. Factory (IDbContextFactory)
```json
"ContextFactoryType": "Factory"
```
- Uses `IDbContextFactory<AppDbContext>`
- Creates new context instances on demand
- No pooling at DbContext level
- Each call to CreateDbContext returns a fresh instance
- Best for: Blazor Server, parallel operations, background services

### 4. Scoped (Request Scoped)
```json
"ContextFactoryType": "Scoped"
```
- Simulates dependency injection scoped lifetime
- One context per HTTP request
- Context is reused within the same request
- Automatically disposed at request end
- Best for: Traditional web API patterns, unit of work scenarios

## Configuration Examples

### High Performance with Pooled Factory
```json
"high-perf-pooled": {
  "ContextFactoryType": "Pooled",
  "DbContextPoolSize": 512,
  "CommandTimeoutSeconds": 30,
  "DisablePooling": false
}
```

### Stress Test Pooled vs Standard
```json
"stress-pooled": {
  "ContextFactoryType": "Pooled",
  "DbContextPoolSize": 256,
  "CommandTimeoutSeconds": 60
},
"stress-standard": {
  "ContextFactoryType": "Standard",
  "DbContextPoolSize": 256,
  "CommandTimeoutSeconds": 60
}
```

### PgBouncer Compatible with Pooled Factory
```json
"pgbouncer-pooled": {
  "ContextFactoryType": "Pooled",
  "DbContextPoolSize": 100,
  "DisablePooling": true,  // Disable Npgsql pooling
  "CommandTimeoutSeconds": 10
}
```

### Factory Pattern for Parallel Operations
```json
"parallel-factory": {
  "ContextFactoryType": "Factory",
  "DisablePooling": false,
  "CommandTimeoutSeconds": 30
}
```

### Scoped Pattern for Traditional Web API
```json
"web-api-scoped": {
  "ContextFactoryType": "Scoped",
  "DisablePooling": false,
  "CommandTimeoutSeconds": 30
}
```

## Performance Comparison

| Factory Type | Memory Usage | CPU Usage | Throughput | GC Pressure |
|-------------|--------------|-----------|------------|-------------|
| Standard | Medium | Medium | Good | Medium |
| Pooled | Low | Low | Excellent | Very Low |
| Factory | High | Medium | Good | High |
| Scoped | Medium | Medium | Good | Medium |

## When to Use Each Type

### Use Pooled Factory When:
- High request volume with short-lived operations
- Memory allocation is a concern
- Want to minimize GC pressure
- Testing maximum throughput scenarios

### Use Standard When:
- Need simple, predictable behavior
- Testing connection pool exhaustion
- Debugging context lifecycle issues
- Baseline performance testing

### Use Factory When:
- Need parallel context operations
- Testing Blazor Server scenarios
- Background service patterns

### Use Scoped When:
- Testing traditional web API patterns
- Need one context per request
- Testing unit of work patterns

## Testing Different Factory Types

### JMeter Test Example
```
GET /db/products/search?target=pooled-factory&page=1&pageSize=100
GET /db/products/search?target=standard&page=1&pageSize=100

Compare:
- Response times
- Memory usage (via /monitor/tables)
- Connection count (via /monitor/connections)
```

### Stress Test Comparison
```bash
# Terminal 1 - Pooled Factory
curl -X POST "http://localhost:5000/stress/execute?target=pooled-factory&pattern=heavy&intensity=20"

# Terminal 2 - Standard Factory  
curl -X POST "http://localhost:5000/stress/execute?target=standard&pattern=heavy&intensity=20"

# Monitor
curl "http://localhost:5000/monitor/connections"
```

## Implementation Details

### PooledDbContextFactory
- Maintains internal pool of DbContext instances
- Calls `DbContext.ChangeTracker.Clear()` on return to pool
- Resets state but keeps compiled queries
- Thread-safe rentals and returns
- Configurable pool size (min/max)

### Standard Factory
- Creates new DbContext for each request
- Relies on options caching for performance
- Each context is independent
- Full cleanup on dispose

## Monitoring Factory Performance

Use these endpoints to monitor the impact of different factory types:

- `/monitor/connections` - Track connection usage
- `/monitor/tables` - Monitor memory and table sizes
- `/metrics` - Prometheus metrics for detailed analysis
- `/stress/stats` - Connection leak detection

## Best Practices

1. **Start with Standard** - Establish baseline performance
2. **Test Pooled for high load** - Compare memory and throughput
3. **Monitor connection leaks** - Different factories handle connections differently
4. **Test with your workload** - Factory performance varies by usage pattern
5. **Consider PgBouncer** - Some factories work better with connection poolers

## Troubleshooting

### Pooled Factory Issues
- **Context state leaking**: Ensure no navigation properties are cached
- **Pool exhaustion**: Increase `DbContextPoolSize`
- **Thread safety**: Pooled contexts are not thread-safe

### Standard Factory Issues  
- **High memory usage**: Normal - each request creates new context
- **GC pressure**: Expected with high request volume
- **Connection leaks**: Check disposal patterns
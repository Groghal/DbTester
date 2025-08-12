# DbTester - PostgreSQL Stress Testing Framework

A specialized .NET 6 Web API designed for stress testing PostgreSQL database stability under various configurations, connection pooling strategies (including PgBouncer), and extreme load conditions. This tool helps identify breaking points, connection leaks, deadlocks, and performance degradation patterns in PostgreSQL deployments.

## Stress Testing Focus

This tool is specifically designed to stress test database stability by:
- **Connection Pool Leak Detection**: Diagnose scenarios where app pool shows 100 connections but database shows 1000+
- **Connection Pool Exhaustion**: Test connection limits and pool behavior under pressure
- **PgBouncer Compatibility**: Evaluate different pooling modes (session, transaction, statement)
- **Concurrency Stress**: Identify deadlocks, race conditions, and locking issues
- **Resource Saturation**: Push CPU, memory, and I/O to limits
- **Failure Recovery**: Test behavior during connection drops and database restarts
- **Long-Running Transactions**: Evaluate system behavior with blocking operations

### Connection Leak Diagnosis

A critical use case is diagnosing connection pool leaks where:
- Application pool is configured for 100 connections maximum
- Database shows 1000+ active connections
- Indicates connections are being created outside the pool or not being properly returned

This typically happens due to:
1. **Direct connection creation** bypassing the pool
2. **Async operations** not properly awaited
3. **Exception handling** that skips connection disposal
4. **Manual connection management** without proper using blocks
5. **Background threads** creating their own connections
6. **EF Core context misuse** (not disposing contexts)

## Features

### Core Capabilities
- **Multi-Configuration Testing**: Switch between different DbContext configurations on-the-fly
- **DbContext Factory Types**:
  - Standard context creation
  - PooledDbContextFactory for high performance
  - IDbContextFactory pattern support
  - Scoped lifetime patterns
- **Connection Strategy Testing**: 
  - Pooled vs non-pooled connections
  - New connection per request
  - Persistent connections (keep-alive)
  - Connection leak simulation
- **Owned Connection Contexts**: Test direct connection management bypassing EF Core pooling
- **Named Context Factory**: Dynamic context creation with different tuning parameters
- **Background Job Stress**: Concurrent background operations to simulate real-world pressure
- **Prometheus Metrics**: Track connection pool health, query times, and failure rates
- **Real-time Monitoring**: Database activity and connection tracking endpoints

### API Endpoints

All endpoints support the `target` parameter to switch between different configuration profiles (e.g., `?target=no-pool`, `?target=pgbouncer-transaction`).

#### Core Operations
- `GET /db/products/{id}` - Get product by ID (`?asNoTracking=true&useCompiled=true`)
- `GET /db/products/search` - Search products (`?name=X&page=1&pageSize=50`)
- `POST /db/products/random-update` - Update random products (`?count=100&batchSize=10`)
- `POST /products/batch` - Batch insert (`?count=1000&payloadKb=1&batchSize=100`)

#### Stress Testing
- `POST /stress/execute` - Execute stress pattern (`?pattern=normal|leak|heavy|long&intensity=10`)
- `GET /stress/stats` - Get connection statistics and leak detection
- `DELETE /stress/cleanup` - Clean up leaked resources
- `POST /stress/shutdown` - Trigger shutdown (`?delaySeconds=5&graceful=true`)

#### Monitoring
- `GET /monitor/connections` - Real-time connection statistics
- `GET /monitor/tables` - Table row counts and sizes in MB (`?target=profile`)
- `GET /info` - Database info and table sizes
- `GET /health/readiness` - Readiness probe
- `GET /metrics` - Prometheus metrics

#### Background Operations
- `POST /seed` - Seed data (`{"productCount": 1000, "customerCount": 100}`)
- `GET /jobs` - List background jobs
- `GET /jobs/{id}` - Get job status

#### Configuration
- `GET /setup` - View current database configuration and all tuning profiles
- `GET /setup/profiles` - List available profiles with descriptions

### Data Model

```
Product
├── Id (int, PK)
├── Sku (string, unique)
├── Name (string, indexed)
├── Price (decimal)
├── CreatedAt (DateTime, indexed)
└── Payload (byte[], configurable size)

Customer
├── Id (int, PK)
├── Email (string, unique)
├── Name (string)
└── CreatedAt (DateTime, indexed)

Order
├── Id (int, PK)
├── CustomerId (int, FK)
├── Total (decimal)
├── CreatedAt (DateTime, indexed)
└── Lines (navigation)

OrderLine
├── Id (int, PK)
├── OrderId (int, FK, indexed)
├── ProductId (int, FK)
├── Quantity (int)
└── UnitPrice (decimal)
```

## Configuration

### Database Settings (appsettings.json)
```json
{
  "Database": {
    "Host": "localhost",
    "Port": 5432,
    "Database": "testdb",
    "Username": "postgres",
    "Password": "your-password",
    "Schema": "test_schema"  // All tables will be created in this schema
  },
  "Tunings": {
    "default": {
      "DbContextPoolSize": 128,
      "CommandTimeoutSeconds": 30,
      "DetailedErrors": false,
      "SensitiveDataLogging": false,
      "DisablePooling": false,
      "NewConnectionPerRequest": false,
      "KeepConnectionsOpen": false,
      "DoNotDisposeConnections": false
    }
  }
}
```

### Tuning Profiles
Configure multiple profiles in `appsettings.json` and switch between them using the `target` parameter:

```json
"Tunings": {
  "default": {
    "DbContextPoolSize": 128,
    "CommandTimeoutSeconds": 30
  },
  "no-pool": {
    "DisablePooling": true,
    "NewConnectionPerRequest": true,
    "DbContextPoolSize": 0
  },
  "small-pool": {
    "DbContextPoolSize": 10,
    "CommandTimeoutSeconds": 5
  },
  "leak-test": {
    "DoNotDisposeConnections": true,
    "KeepConnectionsOpen": true
  },
  "pgbouncer-transaction": {
    "DisablePooling": true,
    "CommandTimeoutSeconds": 10
  }
}
```

Use profiles in JMeter: `GET /db/products/1?target=no-pool`

## Getting Started

### Prerequisites
- .NET 6 SDK
- PostgreSQL 12+ database
- Docker (optional, for containerized deployment)

### Local Development
```bash
# Clone the repository
git clone [repository-url]
cd DbTester

# Restore dependencies
dotnet restore

# Update database connection in appsettings.json
# Run migrations
dotnet run --project src/DbLoadApi

# API will be available at http://localhost:5000
# Swagger UI at http://localhost:5000/swagger
```

### Database Setup

The application uses PostgreSQL with Entity Framework Core migrations. On startup, it will:
1. Create the database if it doesn't exist
2. Create the `test_schema` if it doesn't exist
3. Run EF Core migrations to create required tables
4. All tables are created in `test_schema` for isolation:
   - Products, Customers, Orders, OrderLines (application tables)
   - __EFMigrationsHistory (EF Core migration tracking table)

**Schema Verification:**

To verify tables are in the correct schema:
```bash
psql -U postgres -d testdb -f verify_schema.sql
```

To clean up and reset the schema:
```bash
psql -U postgres -d testdb -f cleanup_schema.sql
```

**Schema Configuration:**
- All tables use `test_schema` instead of public schema
- Configured via `Database.Schema` in appsettings.json
- EF Core migrations history table uses test_schema via MigrationsHistoryTable configuration
- Connection strings include `Search Path=test_schema,public`
  - Explicit schema configuration in DbContext
- To verify: Run `test-schema.sql` after starting the application

### JMeter Integration

This API is designed to be stress tested using Apache JMeter. The endpoints provide various database operation patterns that JMeter can invoke with different thread groups and load patterns.

#### Recommended JMeter Test Plan Structure

1. **Thread Groups** (for different stress patterns):
   - **Connection Pool Stress**: 100-500 threads, ramp-up 10s, loop forever
   - **Connection Leak Detection**: 50 threads creating leaks, monitor connections
   - **Shutdown Under Load**: 200 threads, trigger shutdown after 60s
   - **PgBouncer Compatibility**: 50 threads per pooling mode
   - **Deadlock Generation**: 20-50 threads on same record sets
   - **Mixed Workload**: Combination of reads/writes with different ratios

2. **HTTP Request Samplers** (key endpoints for stress testing):
   ```
   # Test different profiles with same operations
   GET /db/products/${PRODUCT_ID}?target=${PROFILE}
   GET /db/products/search?target=${PROFILE}&page=${PAGE}
   POST /products/batch?target=${PROFILE}&count=${COUNT}
   
   # Stress patterns
   POST /stress/execute?target=${PROFILE}&pattern=${PATTERN}&intensity=${INTENSITY}
   
   # Monitor connections
   GET /monitor/connections?target=${PROFILE}
   GET /stress/stats?target=${PROFILE}
   ```

3. **JMeter Variables** (User Defined Variables):
   ```
   # Profiles are defined in appsettings.json
   PROFILE: ${__RandomFromMultipleVars(default|no-pool|small-pool|leak-test|pgbouncer-transaction)}
   PATTERN: ${__RandomFromMultipleVars(normal|leak|heavy|long)}
   INTENSITY: ${__Random(1,100)}
   COUNT: ${__Random(100,5000)}
   ```

4. **Assertions & Listeners**:
   - Response Time Graph
   - Active Threads Over Time
   - Transactions per Second
   - Error Rate
   - Response Code Assertion (200, 202, 404)

#### JMeter Test Scenarios

##### Scenario 1: Profile Comparison Test
```
Thread Group (100 threads)
├── User Parameters: Cycle through profiles from appsettings.json
│   └── profile: default, no-pool, small-pool, leak-test, pgbouncer-transaction
├── HTTP Request: GET /db/products/search?target=${profile}
├── HTTP Request: POST /products/batch?target=${profile}&count=100
├── HTTP Request: GET /monitor/connections?target=${profile}
└── Constant Timer: 100ms

Expected: Compare connection usage and performance across all configured profiles
```

##### Scenario 2: Connection Leak Detection
```
Thread Group 1 - Normal Operations (50 threads)
├── HTTP Request: POST /stress/execute?target=default&pattern=normal
└── Constant Timer: 500ms

Thread Group 2 - Leak Simulation (10 threads)  
├── HTTP Request: POST /stress/execute?target=leak-test&pattern=leak&intensity=5
└── Constant Timer: 5000ms

Thread Group 3 - Monitor (1 thread)
├── HTTP Request: GET /stress/stats?target=leak-test
├── JSON Assertion: $.leakDetection.isLeaking = true
└── Constant Timer: 2000ms

Expected: Detect when connections exceed pool size
```

##### Scenario 3: Shutdown Under Load
```
Thread Group 1 - Load Generator (200 threads)
├── HTTP Request: POST /stress/execute?target=${profile}&pattern=heavy&intensity=10
└── Loop Count: 100

Thread Group 2 - Shutdown Trigger (1 thread, 60s startup delay)
├── HTTP Request: POST /stress/shutdown?graceful=true&delaySeconds=10
└── HTTP Request: GET /monitor/connections (capture final state)

Expected: Test connection cleanup during shutdown
```

## Performance Testing

### Query Optimization Features
- **Compiled Queries**: Use `useCompiled=true` parameter for optimized query execution
- **No Tracking**: Use `asNoTracking=true` for read-only queries to improve performance
- **Batch Operations**: Configure `batchSize` and `saveEveryN` for optimal batch processing

### Monitoring
- Prometheus metrics available at `/metrics`
- Custom histograms for operation latencies
- Database connection pool statistics at `/monitor/connections`
- Table statistics with row counts and sizes at `/monitor/tables`
- EF Core query execution metrics

## Docker Support

Build and run with Docker:
```bash
docker build -t dbtester .
docker run -p 8080:80 \
  -e Database__Host=your-db-host \
  -e Database__Password=your-password \
  dbtester
```

## Architecture Highlights

### Technologies Used
- **.NET 6**: Modern, cross-platform framework
- **Entity Framework Core 6**: ORM with PostgreSQL provider (Npgsql) and migrations
- **Prometheus.NET**: Metrics collection and monitoring
- **Swashbuckle**: OpenAPI/Swagger documentation
- **Serilog**: Structured logging

### Design Patterns
- **DbContext Factory Pattern**: Dynamic context creation with named configurations
- **Background Service Pattern**: Asynchronous job processing
- **Repository Pattern**: Data access abstraction (LoadService)
- **Compiled Query Pattern**: Performance optimization for frequently executed queries

## License
[Specify your license here]

## Contributing
[Add contribution guidelines if applicable]
namespace DbLoadApi.Options;

public class TuningOptions
{
    // DbContext factory type
    public string? ContextFactoryType { get; set; } = "Standard"; // Standard, Pooled, Factory, Scoped

    public int? DbContextPoolSize { get; set; } = 128; // DbContext pooling, not Npgsql pool
    public int? CommandTimeoutSeconds { get; set; } = 30;
    public bool? DetailedErrors { get; set; } = false;

    public bool? SensitiveDataLogging { get; set; } = false;

    // Connection behavior
    public bool? DisablePooling { get; set; } = false; // Npgsql connection pooling
    public bool? NewConnectionPerRequest { get; set; } = false; // Force Pooling=false and rebuild options per request
    public bool? KeepConnectionsOpen { get; set; } = false; // Keep a persistent open connection per tuning

    public bool? DoNotDisposeConnections { get; set; } =
        false; // Don't dispose per-request connections when DbContext is disposed
}
namespace DbLoadApi.Options;

public class RootDatabaseConfig
{
    public DatabaseOptions Database { get; set; } = new();

    // Keyed by tuning name, include a required "default" entry
    public Dictionary<string, TuningOptions> Tunings { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["default"] = new TuningOptions()
    };
}
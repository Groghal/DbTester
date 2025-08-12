namespace DbLoadApi.Models;

public class BatchJobRequest
{
    public string? Target { get; set; }
    public int Count { get; set; }
    public int PayloadKb { get; set; }
    public int BatchSize { get; set; }
    public int SaveEveryN { get; set; }
    public int SplitSize { get; set; }
}
namespace DbLoadApi.Models;

public class SeedJobRequest
{
    public string? Target { get; set; }
    public int ProductCount { get; set; }
    public int CustomerCount { get; set; }
    public int PayloadKb { get; set; }
    public int? RandomSeed { get; set; }
    public int OrdersPerCustomer { get; set; }
    public int LinesPerOrder { get; set; }
}
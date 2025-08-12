using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace DbLoadApi.Requests;

public class SeedRequest
{
    [DefaultValue(1000)]
    [Range(0, int.MaxValue)]
    public int ProductCount { get; set; } = 1000;

    [DefaultValue(1000)]
    [Range(0, int.MaxValue)]
    public int CustomerCount { get; set; } = 1000;

    [DefaultValue(0)] [Range(0, 10_000)] public int PayloadKb { get; set; } = 0;

    [DefaultValue(null)] public int? RandomSeed { get; set; }

    // Optional: generate orders and lines
    [DefaultValue(0)] [Range(0, 100)] public int OrdersPerCustomer { get; set; } = 0;

    [DefaultValue(0)] [Range(0, 100)] public int LinesPerOrder { get; set; } = 0;
}
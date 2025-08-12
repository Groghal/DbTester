using DbLoadApi.Models;
using DbLoadApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace DbLoadApi.Controllers;

/// <summary>
/// Background insert batches for products.
/// </summary>
[ApiController]
[Route("db/products/batch")]
public class ProductsBatchController : ControllerBase
{
    /// <summary>
    /// Enqueue a background insert job for products.
    /// </summary>
    /// <param name="target">Optional tuning name.</param>
    /// <param name="count">Number of products to insert.</param>
    /// <param name="payloadKb">Payload size per product in KB.</param>
    /// <param name="batchSize">EF Core AddRange batch size.</param>
    /// <param name="saveEveryN">SaveChanges cadence.</param>
    /// <param name="splitSize">Background chunk size.</param>
    /// <param name="jobs">Job service.</param>
    /// <returns>202 Accepted with job status.</returns>
    [HttpPost]
    [ProducesResponseType(typeof(BatchJobStatus), StatusCodes.Status202Accepted)]
    public IActionResult Enqueue(
        [FromQuery] string? target,
        [FromQuery] int count,
        [FromQuery] int? payloadKb,
        [FromQuery] int? batchSize,
        [FromQuery] int? saveEveryN,
        [FromQuery] int? splitSize,
        [FromServices] BackgroundJobService jobs)
    {
        var req = new BatchJobRequest
        {
            Target = target,
            Count = Math.Max(1, count),
            PayloadKb = Math.Max(0, payloadKb ?? 0),
            BatchSize = Math.Max(1, batchSize ?? 100),
            SaveEveryN = Math.Max(1, saveEveryN ?? 100),
            SplitSize = Math.Max(1, splitSize ?? 1000)
        };
        var status = jobs.Enqueue(req);
        Response.Headers.Location = $"/jobs/{status.Id}";
        return Accepted($"/jobs/{status.Id}", status);
    }
}
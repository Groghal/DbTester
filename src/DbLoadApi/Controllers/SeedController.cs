using DbLoadApi.Models;
using DbLoadApi.Requests;
using DbLoadApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace DbLoadApi.Controllers;

/// <summary>
/// Endpoints for background data seeding.
/// </summary>
[ApiController]
[Route("seed")]
public class SeedController : ControllerBase
{
    /// <summary>
    /// Enqueue a background seeding job.
    /// </summary>
    /// <param name="target">Optional tuning name to select DB settings.</param>
    /// <param name="request">Seeding parameters.</param>
    /// <param name="jobs">Job service.</param>
    /// <returns>202 Accepted with job status and Location header.</returns>
    [HttpPost]
    [ProducesResponseType(typeof(BatchJobStatus), StatusCodes.Status202Accepted)]
    public IActionResult EnqueueSeed([FromQuery] string? target, [FromBody] SeedRequest request,
        [FromServices] BackgroundJobService jobs)
    {
        var job = new SeedJobRequest
        {
            Target = target,
            ProductCount = request.ProductCount,
            CustomerCount = request.CustomerCount,
            PayloadKb = request.PayloadKb,
            RandomSeed = request.RandomSeed,
            OrdersPerCustomer = request.OrdersPerCustomer,
            LinesPerOrder = request.LinesPerOrder
        };
        var status = jobs.Enqueue(job);
        Response.Headers.Location = $"/jobs/{status.Id}";
        return Accepted($"/jobs/{status.Id}", status);
    }
}
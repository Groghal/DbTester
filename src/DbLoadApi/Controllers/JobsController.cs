using DbLoadApi.Models;
using DbLoadApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace DbLoadApi.Controllers;

/// <summary>
/// Background job endpoints (insert batches and seeding).
/// </summary>
[ApiController]
[Route("jobs")]
public class JobsController : ControllerBase
{
    /// <summary>
    /// Get a job status.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(BatchJobStatus), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult Get([FromRoute] Guid id, [FromServices] BackgroundJobService jobs)
    {
        return jobs.TryGetStatus(id, out var status) ? Ok(status) : NotFound();
    }

    /// <summary>
    /// List all job statuses.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<BatchJobStatus>), StatusCodes.Status200OK)]
    public IActionResult List([FromServices] BackgroundJobService jobs)
    {
        return Ok(jobs.GetAllStatuses());
    }
}
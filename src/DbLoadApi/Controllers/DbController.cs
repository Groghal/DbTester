using DbLoadApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace DbLoadApi.Controllers;

/// <summary>
/// Database read/search/update endpoints.
/// </summary>
[ApiController]
[Route("db")]
public class DbController : ControllerBase
{
    /// <summary>
    /// Get a product by id.
    /// </summary>
    [HttpGet("products/{id:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProduct(
        [FromRoute] int id,
        [FromQuery] string? target,
        [FromQuery] bool? asNoTracking,
        [FromQuery] bool? useCompiled,
        [FromServices] LoadService service,
        CancellationToken ct)
    {
        var tracking = !(asNoTracking ?? true);
        var product = await service.GetProductAsync(target, id, tracking, useCompiled ?? true, ct);
        return product is null
            ? NotFound()
            : Ok(new { target = string.IsNullOrWhiteSpace(target) ? "default" : target, product });
    }

    /// <summary>
    /// Search products by name.
    /// </summary>
    [HttpGet("products/search")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search(
        [FromQuery] string? target,
        [FromQuery] string? name,
        [FromQuery] int page,
        [FromQuery] int pageSize,
        [FromQuery] bool? asNoTracking,
        [FromServices] LoadService service,
        CancellationToken ct)
    {
        page = page <= 0 ? 1 : page;
        pageSize = pageSize <= 0 || pageSize > 500 ? 50 : pageSize;
        var results = await service.SearchProductsAsync(target, name, page, pageSize, asNoTracking ?? true, ct);
        return Ok(new { target = string.IsNullOrWhiteSpace(target) ? "default" : target, results });
    }

    /// <summary>
    /// Randomly update products without specifying IDs.
    /// </summary>
    [HttpPost("products/random-update")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> RandomUpdate(
        [FromQuery] string? target,
        [FromQuery] int count,
        [FromQuery] int? batchSize,
        [FromQuery] int? saveEveryN,
        [FromServices] LoadService service,
        CancellationToken ct)
    {
        count = Math.Max(1, count);
        var batch = Math.Max(1, batchSize ?? 100);
        var saveEvery = Math.Max(1, saveEveryN ?? 100);
        var updated = await service.UpdateRandomProductsAsync(target, count, batch, saveEvery, ct);
        return Ok(new { target = string.IsNullOrWhiteSpace(target) ? "default" : target, updated });
    }
}
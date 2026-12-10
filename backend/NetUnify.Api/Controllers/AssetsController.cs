using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NetUnify.Api.Http;

namespace NetUnify.Api.Controllers;

[ApiController]
[Authorize(Policy = ApiSecurity.Reader)]
[Route("api/v1/assets")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AssetsController(AssetQueries queries) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] int limit = AssetQueries.DefaultLimit,
        [FromQuery] string? cursor = null, [FromQuery(Name = "operator")] string? operatorFilter = null,
        [FromQuery] string? voltageClass = null, [FromQuery] string? material = null,
        [FromQuery] string? bbox = null, [FromQuery] string? jobId = null,
        CancellationToken cancellationToken = default)
    {
        ApiRequestGuard.CheckQuery(Request, "limit", "cursor", "operator", "voltageClass", "material", "bbox", "jobId");
        var filters = AssetFilters.Parse(operatorFilter, voltageClass, material, bbox, jobId);
        var page = await queries.AssetsAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!,
            limit, cursor, filters, cancellationToken);
        if (page.NextCursor is not null)
        {
            var query = QueryString.Create(filters.QueryValues()
                .Prepend(new("limit", limit.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                .Append(new("cursor", page.NextCursor)));
            Response.Headers.Link = $"</api/v1/assets{query}>; rel=\"next\"";
        }
        return new JsonResult(page.FeatureCollection) { ContentType = "application/geo+json" };
    }
}

[ApiController]
[Authorize(Policy = ApiSecurity.Reader)]
[Route("api/v1/insights")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class InsightsController(AssetQueries queries) : ControllerBase
{
    [HttpGet]
    public Task<InsightsDto> Get([FromQuery(Name = "operator")] string? operatorFilter = null,
        [FromQuery] string? voltageClass = null, [FromQuery] string? material = null,
        [FromQuery] string? bbox = null, [FromQuery] string? jobId = null,
        CancellationToken cancellationToken = default)
    {
        ApiRequestGuard.CheckQuery(Request, "operator", "voltageClass", "material", "bbox", "jobId");
        return queries.InsightsAsync(AssetFilters.Parse(operatorFilter, voltageClass, material, bbox, jobId),
            cancellationToken);
    }
}

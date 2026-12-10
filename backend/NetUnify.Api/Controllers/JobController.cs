using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NetUnify.Api.Execution;
using NetUnify.Api.Http;
using NetUnify.Api.Models;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Controllers;

[ApiController]
[Authorize(Policy = ApiSecurity.Reader)]
[Route("api/v1/jobs")]
[RequestSizeLimit(16384)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class JobsController(
    DurableJobService jobs, IDurableImportJobRepository repository, ApiQueries queries) : ControllerBase
{
    [HttpGet]
    public Task<ApiPage<Contracts.JobDto>> Get([FromQuery] int limit = 50,
        [FromQuery] string? cursor = null, [FromQuery(Name = "operator")] string? operatorFilter = null,
        [FromQuery] string? status = null, CancellationToken cancellationToken = default)
    {
        CheckQuery("limit", "cursor", "operator", "status");
        return queries.JobsAsync(Actor, limit, cursor, operatorFilter, status, cancellationToken);
    }

    [HttpGet("{id:guid}")]
    public async Task<JobDetailDto> Detail(Guid id, CancellationToken ct) =>
        JobResponses.Detail(await RequireJobAsync(id, ct));

    [HttpPost]
    [Authorize(Policy = ApiSecurity.Admin)]
    [ServiceFilter(typeof(ApiAntiforgeryFilter))]
    public async Task<IActionResult> Create([FromBody] CreateJobRequest request, CancellationToken ct)
    {
        var accepted = await jobs.SubmitAsync(new JobSubmission(request.SourceProfile, Actor,
            Key(), request.MappingVersion, Trace()), ct);
        return Accepted("/api/v1/jobs/" + accepted.Job.JobId, JobResponses.Detail(accepted.Job));
    }

    [HttpPost("{id:guid}/retry")]
    [Authorize(Policy = ApiSecurity.Admin)]
    [ServiceFilter(typeof(ApiAntiforgeryFilter))]
    public async Task<IActionResult> Retry(Guid id, CancellationToken ct)
    {
        await EmptyBodyAsync(ct);
        var accepted = await jobs.RetryAsync(id, Actor, Key(), Trace(), ct);
        return Accepted("/api/v1/jobs/" + accepted.Job.JobId, JobResponses.Detail(accepted.Job));
    }

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = ApiSecurity.Admin)]
    [ServiceFilter(typeof(ApiAntiforgeryFilter))]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    {
        await EmptyBodyAsync(ct);
        var job = await jobs.CancelAsync(id, Actor, Trace(), ct) ?? throw new ApiException(404, "JOB_NOT_FOUND");
        return Accepted(new { job.JobId, status = JobResponses.Status(job.Status), job.CancelRequested });
    }

    [HttpGet("{id:guid}/errors")]
    public Task<ApiPage<ErrorDto>> Errors(Guid id, [FromQuery] int limit = 50,
        [FromQuery] string? cursor = null, CancellationToken cancellationToken = default)
    {
        CheckQuery("limit", "cursor");
        return queries.ErrorsAsync(id, Actor, limit, cursor, cancellationToken);
    }

    [HttpGet("{id:guid}/audit")]
    public Task<ApiPage<AuditDto>> Audit(Guid id, [FromQuery] int limit = 50,
        [FromQuery] string? cursor = null, CancellationToken cancellationToken = default)
    {
        CheckQuery("limit", "cursor");
        return queries.AuditAsync(id, Actor, limit, cursor, cancellationToken);
    }

    [HttpGet("{id:guid}/exports/assets")]
    public async Task<IActionResult> ExportAssets(Guid id, CancellationToken ct)
    {
        var job = await RequireJobAsync(id, ct);
        if (job.Status != ImportJobStatus.Succeeded) throw new ApiException(409, "RESULT_NOT_AVAILABLE");
        var result = await repository.GetResultAsync(id, ct) ?? throw new ApiException(409, "RESULT_NOT_AVAILABLE");
        Response.Headers.ContentDisposition = $"attachment; filename=\"netunify-{id:D}.geojson\"";
        return new JsonResult(JobExports.GeoJson(result)) { ContentType = "application/geo+json" };
    }

    [HttpGet("{id:guid}/exports/errors")]
    public async Task<IActionResult> ExportErrors(Guid id, CancellationToken ct)
    {
        var job = await RequireJobAsync(id, ct);
        if (job.Status is ImportJobStatus.Queued or ImportJobStatus.Running)
            throw new ApiException(409, "RESULT_NOT_AVAILABLE");
        var result = await repository.GetResultAsync(id, ct);
        return File(JobExports.ErrorsCsv(id, result?.Quarantine ?? Array.Empty<QuarantineRecord>()),
            "text/csv; charset=utf-8", $"netunify-{id:D}-errors.csv");
    }

    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private string Trace() => HttpContext.TraceIdentifier.Length <= 64
        ? HttpContext.TraceIdentifier : System.Diagnostics.Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");
    private async Task<StoredImportJob> RequireJobAsync(Guid id, CancellationToken ct) =>
        await jobs.GetAsync(id, ct) ?? throw new ApiException(404, "JOB_NOT_FOUND");

    private string Key()
    {
        var values = Request.Headers["Idempotency-Key"];
        if (values.Count != 1 || string.IsNullOrEmpty(values[0]) || values[0]!.Length > 128
            || values[0]!.Any(c => c < 33 || c > 126))
            throw new ApiException(400, "INVALID_IDEMPOTENCY_KEY");
        return values[0]!;
    }

    private void CheckQuery(params string[] allowed)
    {
        if (Request.Query.TryGetValue("cursor", out var cursors)
            && cursors.Count == 1 && string.IsNullOrWhiteSpace(cursors[0]))
            throw new ApiException(400, "INVALID_CURSOR");
        if (Request.Query.Any(q => !allowed.Contains(q.Key, StringComparer.Ordinal)
            || q.Value.Count != 1 || string.IsNullOrWhiteSpace(q.Value[0])))
            throw new ApiException(400, "INVALID_REQUEST");
    }

    private async Task EmptyBodyAsync(CancellationToken ct)
    {
        var buffer = new byte[1];
        if (await Request.Body.ReadAsync(buffer, ct) != 0) throw new ApiException(400, "INVALID_REQUEST");
    }
}

[ApiController]
[Authorize(Policy = ApiSecurity.Reader)]
[Route("api/v1/sources")]
public sealed class SourcesController(SourceCatalog catalog) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public object Get() => catalog.Response();
}

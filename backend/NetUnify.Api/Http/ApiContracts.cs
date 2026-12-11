using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using NetUnify.Api.Contracts;
using NetUnify.Api.Models;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Http;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateJobRequest(
    [Required, MaxLength(64)] string SourceProfile,
    [MaxLength(64)] string? MappingVersion = null,
    double[]? Bbox = null)
{
    /// <summary>
    /// Alleen voor gebiedsprofielen: WGS84 west,zuid,oost,noord (zoals het kaartfilter). De server rekent om
    /// naar het kleinste RD-gebied in hele meters dat deze bbox bevat en valideert dat (max. 25 km²).
    /// </summary>
    public RdArea? Area()
    {
        if (Bbox is null) return null;
        if (Bbox.Length != 4 || Bbox.Any(v => !double.IsFinite(v))) throw new ApiException(400, "INVALID_BBOX");
        double west = Bbox[0], south = Bbox[1], east = Bbox[2], north = Bbox[3];
        if (west >= east || south >= north
            || west < Wgs84Bbox.MinLongitude || east > Wgs84Bbox.MaxLongitude
            || south < Wgs84Bbox.MinLatitude || north > Wgs84Bbox.MaxLatitude)
            throw new ApiException(400, "INVALID_BBOX");
        return RdArea.Covering(Mapping.RdToWgs84Transformer.Wgs84BoxToRd(west, south, east, north).EnvelopeInternal);
    }
}

public sealed record ApiPage<T>(IReadOnlyList<T> Items, string? NextCursor);
public sealed record JobDetailDto(
    Guid JobId, string Operator, string Dataset, string Status, DateTimeOffset SubmittedAt,
    JobCountsDto? Counts, string SourceProfile, string Discipline, JsonElement Selection,
    string MappingVersion, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt, Guid? RetryOf,
    bool CancelRequested, bool CountsAreFinal, string? ErrorCode, bool ResultAvailable);

public static class JobResponses
{
    public static string Status(ImportJobStatus status) => status.ToString().ToLowerInvariant();
    public static JobCountsDto? Counts(StoredImportJob job) => job.Read is null ? null
        : new(job.Read.Value, job.Accepted ?? 0, job.Quarantined ?? 0);
    public static JobDto Summary(StoredImportJob job) =>
        new(job.JobId, job.Operator, job.Dataset, Status(job.Status), job.SubmittedAt, Counts(job));
    public static JobDetailDto Detail(StoredImportJob job) =>
        new(job.JobId, job.Operator, job.Dataset, Status(job.Status), job.SubmittedAt, Counts(job),
            job.SourceProfile, job.Discipline, Selection(job.SelectionJson), job.MappingVersion,
            job.StartedAt, job.FinishedAt, job.RetryOf, job.CancelRequested, job.CountsAreFinal,
            job.ErrorCode, job.Status == ImportJobStatus.Succeeded);
    public static JsonElement Selection(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }
}

public sealed record ErrorDto(int RecordNumber, string? SourceRecordId, string ReasonCode);
public sealed record AuditDto(Guid EventId, DateTimeOffset At, string EventType, string ActorId,
    string? FromStatus, string ToStatus, string? ErrorCode, string? TraceId);

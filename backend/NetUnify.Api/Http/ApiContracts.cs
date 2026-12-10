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
    [MaxLength(64)] string? MappingVersion = null);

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

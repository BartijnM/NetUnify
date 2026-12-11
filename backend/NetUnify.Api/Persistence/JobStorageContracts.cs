using NetUnify.Api.Models;

namespace NetUnify.Api.Persistence;

public sealed class JobStorageOptions
{
    public string Provider { get; set; } = "Sqlite";
    public string ConnectionString { get; set; } = "";
    public int QueueCapacity { get; set; } = 10;
    public int LeaseSeconds { get; set; } = 90;
    public int MaxResultGeometryBytes { get; set; } = 16 * 1024 * 1024;

    public void Validate()
    {
        if (Provider is not ("Sqlite" or "SqlServer"))
            throw new InvalidOperationException("Storage:Provider must be Sqlite or SqlServer.");
        if (string.IsNullOrWhiteSpace(ConnectionString))
            throw new InvalidOperationException("Storage:ConnectionString is required.");
        if (QueueCapacity is < 1 or > 100 || LeaseSeconds is < 30 or > 300
            || MaxResultGeometryBytes is < 1024 or > 64 * 1024 * 1024)
            throw new InvalidOperationException("Storage limits are outside their supported ranges.");
    }
}

public sealed class JobStorageException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>
/// Toegestaan bronprofiel. Vaste profielen (-sample) hebben één vaste selectie. Gebiedsprofielen (-gebied)
/// krijgen per job een vrij gekozen RD-gebied (<see cref="RdArea"/>); hun SelectionJson beschrijft hier
/// alleen de grenzen. Beide soorten gebruiken dezelfde mappers en mappingversies per bron.
/// </summary>
public sealed record ImportSourceProfile(
    string Key, string Operator, string Dataset, string MappingVersion,
    string SelectionJson, string VoltageClass, int RecordLimit, bool AreaSelection = false)
{
    public string Discipline => "electricity";

    public const string AreaTemplateJson =
        """{"kind":"area","crs":"EPSG:28992","maxAreaKm2":25,"maxRecords":5000}""";

    public static IReadOnlyList<ImportSourceProfile> All { get; } = Array.AsReadOnly(new[]
    {
        new ImportSourceProfile("liander-lv-sample", "Liander",
            "Liander_Open_Data_Elektra/112", "liander-lv-v1",
            """{"kind":"bbox","crs":"EPSG:28992","bbox":[210650,467800,210850,468000]}""", "LV", 100),
        new ImportSourceProfile("enexis-mv-sample", "Enexis",
            "ProvincieGroningen/EnergieEnexis/2", "enexis-mv-v1",
            """{"kind":"bbox","crs":"EPSG:28992","bbox":[252500,608250,252700,608450]}""", "MV", 100),
        new ImportSourceProfile("stedin-mv-sample", "Stedin",
            "Stedin/Middenspanningsverbindingen", "stedin-mv-v1",
            """{"kind":"firstActiveRecords","crs":"EPSG:28992","limit":3,"bbox":null}""", "MV", 3),
        new ImportSourceProfile("liander-lv-gebied", "Liander",
            "Liander_Open_Data_Elektra/112", "liander-lv-v1", AreaTemplateJson, "LV", RdArea.MaxRecords, true),
        new ImportSourceProfile("enexis-mv-gebied", "Enexis",
            "ProvincieGroningen/EnergieEnexis/2", "enexis-mv-v1", AreaTemplateJson, "MV", RdArea.MaxRecords, true),
        new ImportSourceProfile("stedin-mv-gebied", "Stedin",
            "Stedin/Middenspanningsverbindingen", "stedin-mv-v1", AreaTemplateJson, "MV", RdArea.MaxRecords, true)
    });

    public static ImportSourceProfile Get(string key) =>
        All.SingleOrDefault(p => p.Key == key)
        ?? throw new JobStorageException("SOURCE_UNAVAILABLE", "The source profile is not supported.");
}

public sealed record JobSubmission(
    string SourceProfile, string ActorId, string IdempotencyKey,
    string? MappingVersion = null, string? TraceId = null, RdArea? Area = null);

public sealed record StoredImportJob(
    Guid JobId, string SourceProfile, string Operator, string Dataset,
    string Discipline, string MappingVersion, string SelectionJson,
    ImportJobStatus Status, string ActorId, DateTimeOffset SubmittedAt,
    DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt, Guid? RetryOf,
    bool CancelRequested, long? Read, long? Accepted, long? Quarantined,
    bool CountsAreFinal, string? ErrorCode, long Revision);

public sealed record JobSubmissionResult(StoredImportJob Job, bool Reused);
public sealed record JobClaim(
    StoredImportJob Job, Guid Token, string WorkerId, DateTimeOffset LeaseUntil);

public sealed record ImportQualityCounters(
    long? SourceIdsPresent = null, long? ExtraDuplicateOccurrences = null,
    long? DuplicateRejectedRecords = null, long? GeometriesUsable = null);

public sealed record SnapshotMetadata(
    string SourceDataset, DateTimeOffset RetrievedAt,
    DateTimeOffset? SourceDate = null, ImportQualityCounters? Quality = null);

public sealed record PublishedSnapshot(
    Guid SnapshotId, Guid JobId, string SourceProfile, string MappingVersion,
    string SourceDataset, DateTimeOffset RetrievedAt, DateTimeOffset? SourceDate,
    DateTimeOffset PublishedAt, ImportQualityCounters? Quality);

public sealed record StoredAuditEvent(
    Guid EventId, Guid JobId, string EventType, string ActorId,
    ImportJobStatus? FromStatus, ImportJobStatus ToStatus,
    DateTimeOffset At, string? ErrorCode, string? TraceId);

public enum JobCompletionOutcome { Succeeded, AlreadyCompleted, Cancelled, ClaimLost }

public interface IDurableImportJobRepository
{
    Task<JobSubmissionResult> SubmitAsync(JobSubmission submission, DateTimeOffset now,
        CancellationToken cancellationToken = default);
    Task<JobSubmissionResult> RetryAsync(Guid previousJobId, string actorId,
        string idempotencyKey, DateTimeOffset now, string? traceId = null,
        CancellationToken cancellationToken = default);
    Task<StoredImportJob?> GetJobAsync(Guid jobId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<StoredImportJob>> GetJobsAsync(int limit = 50,
        CancellationToken cancellationToken = default);
    Task<JobClaim?> TryClaimNextAsync(string workerId, DateTimeOffset now,
        CancellationToken cancellationToken = default);
    Task<JobClaim?> TryClaimAsync(Guid jobId, string workerId, DateTimeOffset now,
        CancellationToken cancellationToken = default);
    Task<bool> HeartbeatAsync(JobClaim claim, DateTimeOffset now,
        CancellationToken cancellationToken = default);
    Task<bool> UpdateProgressAsync(JobClaim claim, long read, long accepted,
        long quarantined, DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<StoredImportJob?> RequestCancellationAsync(Guid jobId, string actorId,
        DateTimeOffset now, string? traceId = null, CancellationToken cancellationToken = default);
    Task<bool> AcknowledgeCancellationAsync(JobClaim claim, DateTimeOffset now,
        CancellationToken cancellationToken = default);
    Task<bool> FailAsync(JobClaim claim, string errorCode, DateTimeOffset now,
        CancellationToken cancellationToken = default);
    Task<int> RecoverExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<JobCompletionOutcome> CompleteAsync(JobClaim claim, ImportResult result,
        SnapshotMetadata metadata, DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<ImportResult?> GetResultAsync(Guid jobId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PublishedSnapshot>> GetPublishedSnapshotsAsync(
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<StoredAuditEvent>> GetAuditAsync(Guid jobId, int limit = 200,
        CancellationToken cancellationToken = default);
}

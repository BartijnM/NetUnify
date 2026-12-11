using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;
using NetUnify.Api.Models;

namespace NetUnify.Api.Persistence;

public sealed class EfImportJobRepository(
    IDbContextFactory<NetUnifyDbContext> factory,
    JobStorageOptions options, TimeProvider? timeProvider = null) : IDurableImportJobRepository
{
    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;
    private sealed class ClaimExpiredDuringWriteException : Exception;
    private DateTimeOffset EffectiveTime(DateTimeOffset requested) =>
        Time(Math.Max(requested.UtcTicks, _clock.GetUtcNow().UtcTicks));
    private static readonly HashSet<string> FailureCodes = new(StringComparer.Ordinal)
    {
        "SOURCE_HTTP_ERROR", "SOURCE_INVALID_RESPONSE", "SOURCE_FILES_MISSING",
        "SOURCE_UNAVAILABLE", "MAPPING_VERSION_UNSUPPORTED", "JOB_TIMEOUT",
        "WORKER_INTERRUPTED", "IMPORT_FAILED", "SELECTION_TOO_LARGE"
    };

    public Task<JobSubmissionResult> SubmitAsync(JobSubmission submission,
        DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(submission);
        ValidateActorAndKey(submission.ActorId, submission.IdempotencyKey);
        OptionalText(submission.TraceId, 64, nameof(submission.TraceId));
        var profile = ImportSourceProfile.Get(submission.SourceProfile);
        if (submission.MappingVersion is not null && submission.MappingVersion != profile.MappingVersion)
            throw Error("MAPPING_VERSION_UNSUPPORTED", "The requested mapping version is unavailable.");
        if (profile.AreaSelection)
            profile = profile with
            {
                SelectionJson = (submission.Area ?? throw Error("AREA_REQUIRED", "This profile needs an area."))
                    .ToSelectionJson()
            };
        else if (submission.Area is not null)
            throw Error("AREA_NOT_ALLOWED", "This profile has a fixed selection.");
        var hash = RequestHash("submit", profile.Key, profile.MappingVersion, profile.SelectionJson);
        return WriteAsync(async db => await SubmitCoreAsync(db, profile, submission.ActorId,
            submission.IdempotencyKey, hash, now, null, submission.TraceId, cancellationToken),
            cancellationToken);
    }

    public Task<JobSubmissionResult> RetryAsync(Guid previousJobId, string actorId,
        string idempotencyKey, DateTimeOffset now, string? traceId = null,
        CancellationToken cancellationToken = default)
    {
        ValidateActorAndKey(actorId, idempotencyKey);
        OptionalText(traceId, 64, nameof(traceId));
        return WriteAsync(async db =>
        {
            now = EffectiveTime(now);
            var previous = await db.Jobs.SingleOrDefaultAsync(j => j.Id == previousJobId, cancellationToken)
                ?? throw Error("JOB_NOT_FOUND", "The previous job was not found.");
            var profile = ImportSourceProfile.Get(previous.SourceProfile);
            profile = profile with
            {
                Operator = previous.Operator, Dataset = previous.Dataset,
                MappingVersion = previous.MappingVersion, SelectionJson = previous.SelectionJson
            };
            var hash = RequestHash("retry", previousJobId, profile.Key,
                profile.MappingVersion, profile.SelectionJson);
            var existing = await ExistingSubmissionAsync(db, actorId, idempotencyKey, hash, cancellationToken);
            if (existing is not null) return existing;
            if (previous.Status is not (ImportJobStatus.Failed or ImportJobStatus.Cancelled))
                throw Error("INVALID_JOB_STATE", "Only failed or cancelled jobs can be retried.");
            RequireTime(now, previous.FinishedAtUtcTicks ?? previous.SubmittedAtUtcTicks, nameof(now));
            return await SubmitCoreAsync(db, profile, actorId, idempotencyKey, hash, now,
                previous.Id, traceId, cancellationToken);
        }, cancellationToken);
    }

    public async Task<StoredImportJob?> GetJobAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var entity = await db.Jobs.AsNoTracking().SingleOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        return entity is null ? null : ToJob(entity);
    }

    public async Task<IReadOnlyList<StoredImportJob>> GetJobsAsync(int limit = 50,
        CancellationToken cancellationToken = default)
    {
        if (limit is < 1 or > 200) throw new ArgumentOutOfRangeException(nameof(limit));
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var rows = await db.Jobs.AsNoTracking().OrderByDescending(j => j.SubmittedAtUtcTicks)
            .ThenBy(j => j.Id).Take(limit).ToArrayAsync(cancellationToken);
        return Array.AsReadOnly(rows.Select(ToJob).ToArray());
    }

    public Task<JobClaim?> TryClaimNextAsync(string workerId, DateTimeOffset now,
        CancellationToken cancellationToken = default) =>
        ClaimAsync(null, workerId, now, cancellationToken);

    public Task<JobClaim?> TryClaimAsync(Guid jobId, string workerId, DateTimeOffset now,
        CancellationToken cancellationToken = default) =>
        ClaimAsync(jobId, workerId, now, cancellationToken);

    private Task<JobClaim?> ClaimAsync(Guid? jobId, string workerId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        RequiredText(workerId, 128, nameof(workerId));
        var token = Guid.NewGuid(); // Stable across execution-strategy retries of this call.
        return WriteAsync<JobClaim?>(async db =>
        {
            now = EffectiveTime(now);
            var slot = await SlotAsync(db, cancellationToken);
            if (slot.Token == token && slot.WorkerId == workerId
                && slot.LeaseUntilUtcTicks > now.UtcTicks)
            {
                var already = await db.Jobs.SingleAsync(j => j.Id == slot.JobId, cancellationToken);
                return ToClaim(already, slot);
            }
            await RecoverCoreAsync(db, slot, now, cancellationToken);
            if (slot.JobId is not null) return null;
            var query = db.Jobs.Where(j => j.Status == ImportJobStatus.Queued
                && j.SubmittedAtUtcTicks <= now.UtcTicks);
            if (jobId is not null) query = query.Where(j => j.Id == jobId.Value);
            var job = await query.OrderBy(j => j.SubmittedAtUtcTicks).ThenBy(j => j.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (job is null) return null;
            job.Status = ImportJobStatus.Running;
            job.StartedAtUtcTicks = now.UtcTicks;
            job.ClaimToken = token;
            job.Revision++;
            slot.JobId = job.Id;
            slot.Token = token;
            slot.WorkerId = workerId;
            slot.LeaseUntilUtcTicks = now.AddSeconds(options.LeaseSeconds).UtcTicks;
            slot.Revision++;
            Audit(db, job, "started", workerId, ImportJobStatus.Queued, now);
            return ToClaim(job, slot);
        }, cancellationToken);
    }

    public Task<bool> HeartbeatAsync(JobClaim claim, DateTimeOffset now,
        CancellationToken cancellationToken = default) =>
        WriteAsync(async db =>
        {
            var (job, slot) = await LiveClaimAsync(db, claim, now, cancellationToken);
            if (job is null) return false;
            RequireTime(now, job.StartedAtUtcTicks!.Value, nameof(now));
            slot.LeaseUntilUtcTicks = Math.Max(slot.LeaseUntilUtcTicks!.Value,
                EffectiveTime(now).AddSeconds(options.LeaseSeconds).UtcTicks);
            slot.Revision++;
            return true;
        }, cancellationToken);

    public Task<bool> UpdateProgressAsync(JobClaim claim, long read, long accepted,
        long quarantined, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        if (read < 0 || accepted < 0 || quarantined < 0
            || accepted > read || quarantined > read || accepted > read - quarantined)
            throw new ArgumentOutOfRangeException(nameof(read), "Progress counts are inconsistent.");
        return WriteAsync(async db =>
        {
            var (job, _) = await LiveClaimAsync(db, claim, now, cancellationToken);
            if (job is null) return false;
            RequireTime(now, job.StartedAtUtcTicks!.Value, nameof(now));
            if (read > ImportSourceProfile.Get(job.SourceProfile).RecordLimit
                || read < (job.Read ?? 0) || accepted < (job.Accepted ?? 0)
                || quarantined < (job.Quarantined ?? 0))
                throw new ArgumentException("Progress must stay bounded and cannot decrease.");
            job.Read = read;
            job.Accepted = accepted;
            job.Quarantined = quarantined;
            job.CountsAreFinal = false;
            job.Revision++;
            return true;
        }, cancellationToken);
    }

    public Task<StoredImportJob?> RequestCancellationAsync(Guid jobId, string actorId,
        DateTimeOffset now, string? traceId = null, CancellationToken cancellationToken = default)
    {
        RequiredText(actorId, 200, nameof(actorId));
        OptionalText(traceId, 64, nameof(traceId));
        return WriteAsync<StoredImportJob?>(async db =>
        {
            now = EffectiveTime(now);
            var job = await db.Jobs.SingleOrDefaultAsync(j => j.Id == jobId, cancellationToken);
            if (job is null) return null;
            if (job.Status == ImportJobStatus.Cancelled) return ToJob(job);
            if (job.Status is ImportJobStatus.Succeeded or ImportJobStatus.Failed)
                throw Error("CANCEL_TOO_LATE", "The job has already finished.");
            RequireTime(now, job.StartedAtUtcTicks ?? job.SubmittedAtUtcTicks, nameof(now));
            if (job.CancelRequested) return ToJob(job);
            job.CancelRequested = true;
            job.Revision++;
            if (job.Status == ImportJobStatus.Queued)
            {
                job.Status = ImportJobStatus.Cancelled;
                job.FinishedAtUtcTicks = now.UtcTicks;
                Audit(db, job, "cancelled", actorId, ImportJobStatus.Queued, now, traceId: traceId);
            }
            else Audit(db, job, "cancellation-requested", actorId, ImportJobStatus.Running, now, traceId: traceId);
            return ToJob(job);
        }, cancellationToken);
    }

    public Task<bool> AcknowledgeCancellationAsync(JobClaim claim, DateTimeOffset now,
        CancellationToken cancellationToken = default) =>
        WriteAsync(async db =>
        {
            var (job, slot) = await LiveClaimAsync(db, claim, now, cancellationToken);
            if (job is null) return false;
            if (!job.CancelRequested)
                throw Error("INVALID_JOB_STATE", "Cancellation was not requested.");
            RequireTime(now, job.StartedAtUtcTicks!.Value, nameof(now));
            Finish(db, job, slot, ImportJobStatus.Cancelled, "cancelled", claim.WorkerId, now);
            return true;
        }, cancellationToken);

    public Task<bool> FailAsync(JobClaim claim, string errorCode, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        if (!FailureCodes.Contains(errorCode))
            throw new ArgumentException("Use a supported safe error code.", nameof(errorCode));
        return WriteAsync(async db =>
        {
            var (job, slot) = await LiveClaimAsync(db, claim, now, cancellationToken);
            if (job is null) return false;
            RequireTime(now, job.StartedAtUtcTicks!.Value, nameof(now));
            Finish(db, job, slot, ImportJobStatus.Failed, "failed", claim.WorkerId, now, errorCode);
            return true;
        }, cancellationToken);
    }

    public Task<int> RecoverExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken = default) =>
        WriteAsync(async db => await RecoverCoreAsync(db,
            await SlotAsync(db, cancellationToken), now, cancellationToken), cancellationToken);

    public async Task<JobCompletionOutcome> CompleteAsync(JobClaim claim, ImportResult result,
        SnapshotMetadata metadata, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(claim);
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(metadata);
        if (result.JobId != claim.Job.JobId)
            throw new ArgumentException("The result belongs to another job.", nameof(result));
        try
        {
            return await WriteAsync(async db =>
            {
                var existing = await db.Jobs.SingleOrDefaultAsync(j => j.Id == claim.Job.JobId, cancellationToken);
                if (existing?.Status == ImportJobStatus.Succeeded && existing.ClaimToken == claim.Token)
                    return JobCompletionOutcome.AlreadyCompleted;
                var (job, slot) = await LiveClaimAsync(db, claim, now, cancellationToken);
                if (job is null) return JobCompletionOutcome.ClaimLost;
                RequireTime(now, job.StartedAtUtcTicks!.Value, nameof(now));
                if (job.CancelRequested)
                {
                    Finish(db, job, slot, ImportJobStatus.Cancelled, "cancelled", claim.WorkerId, now);
                    return JobCompletionOutcome.Cancelled;
                }
                var snapshot = PreparePublication(db, job, result, metadata, now);
                var publication = await db.PublishedDatasets
                    .SingleOrDefaultAsync(p => p.SourceProfile == job.SourceProfile, cancellationToken);
                if (publication is null)
                    db.PublishedDatasets.Add(new PublishedDatasetEntity
                    {
                        SourceProfile = job.SourceProfile, SnapshotId = snapshot.Id
                    });
                else publication.SnapshotId = snapshot.Id;
                if (slot.LeaseUntilUtcTicks <= EffectiveTime(now).UtcTicks)
                    throw new ClaimExpiredDuringWriteException();
                job.Read = result.Read;
                job.Accepted = result.Assets.Count;
                job.Quarantined = result.Quarantine.Count;
                job.CountsAreFinal = true;
                Finish(db, job, slot, ImportJobStatus.Succeeded, "published", claim.WorkerId, now);
                return JobCompletionOutcome.Succeeded;
            }, cancellationToken);
        }
        catch (ClaimExpiredDuringWriteException)
        {
            return JobCompletionOutcome.ClaimLost;
        }
    }

    public async Task<ImportResult?> GetResultAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var job = await db.Jobs.AsNoTracking().SingleOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (job?.Status != ImportJobStatus.Succeeded) return null;
        var snapshot = await db.Snapshots.AsNoTracking().SingleAsync(s => s.JobId == jobId, cancellationToken);
        var assets = await db.Assets.AsNoTracking().Where(a => a.SnapshotId == snapshot.Id)
            .OrderBy(a => a.SourceRecordId).ToArrayAsync(cancellationToken);
        var errors = await db.Quarantine.AsNoTracking().Where(q => q.SnapshotId == snapshot.Id)
            .OrderBy(q => q.RecordNumber).ThenBy(q => q.Id).ToArrayAsync(cancellationToken);
        var mappedAssets = assets.Select(a =>
        {
            var geometry = new WKBReader().Read(a.GeometryWkb) as MultiLineString
                ?? throw new InvalidOperationException("Stored geometry is not a MultiLineString.");
            geometry.SRID = a.Srid;
            return new Asset(a.Id, a.Operator, a.SourceDataset, a.SourceRecordId,
                a.Discipline, a.AssetType, a.VoltageClass, a.VoltageKv, a.Material, geometry, a.JobId);
        }).ToArray();
        return new ImportResult(job.Id, snapshot.MappingVersion, checked((int)job.Read!.Value),
            Array.AsReadOnly(mappedAssets),
            Array.AsReadOnly(errors.Select(q => new QuarantineRecord(q.JobId,
                q.RecordNumber, q.SourceRecordId, q.ReasonCode)).ToArray()));
    }

    public async Task<IReadOnlyList<PublishedSnapshot>> GetPublishedSnapshotsAsync(
        CancellationToken cancellationToken = default)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var rows = await (from p in db.PublishedDatasets.AsNoTracking()
            join s in db.Snapshots.AsNoTracking() on p.SnapshotId equals s.Id
            orderby s.SourceProfile select s).ToArrayAsync(cancellationToken);
        return Array.AsReadOnly(rows.Select(s => new PublishedSnapshot(s.Id, s.JobId,
            s.SourceProfile, s.MappingVersion, s.SourceDataset, Time(s.RetrievedAtUtcTicks),
            OptionalTime(s.SourceDateUtcTicks), Time(s.PublishedAtUtcTicks),
            s.QualityJson is null ? null : JsonSerializer.Deserialize<ImportQualityCounters>(s.QualityJson)))
            .ToArray());
    }

    public async Task<IReadOnlyList<StoredAuditEvent>> GetAuditAsync(Guid jobId, int limit = 200,
        CancellationToken cancellationToken = default)
    {
        if (limit is < 1 or > 200) throw new ArgumentOutOfRangeException(nameof(limit));
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var rows = await db.Audit.AsNoTracking().Where(a => a.JobId == jobId)
            .OrderBy(a => a.AtUtcTicks).ThenBy(a => a.Id).Take(limit).ToArrayAsync(cancellationToken);
        return Array.AsReadOnly(rows.Select(a => new StoredAuditEvent(a.Id, a.JobId,
            a.EventType, a.ActorId, a.FromStatus, a.ToStatus, Time(a.AtUtcTicks),
            a.ErrorCode, a.TraceId)).ToArray());
    }

    private async Task<T> WriteAsync<T>(Func<NetUnifyDbContext, Task<T>> action,
        CancellationToken cancellationToken)
    {
        await using var strategyContext = await factory.CreateDbContextAsync(cancellationToken);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);
            // Every repository writer locks the same seeded row before reading mutable state.
            var changed = await db.WorkerSlots.Where(s => s.Id == 1).ExecuteUpdateAsync(
                setters => setters.SetProperty(s => s.Revision, s => s.Revision + 1), cancellationToken);
            if (changed != 1) throw new InvalidOperationException("Apply the database migrations first.");
            var value = await action(db);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return value;
        });
    }

    private async Task<JobSubmissionResult> SubmitCoreAsync(NetUnifyDbContext db,
        ImportSourceProfile profile, string actorId, string key, string hash,
        DateTimeOffset now, Guid? retryOf, string? traceId, CancellationToken cancellationToken)
    {
        var existing = await ExistingSubmissionAsync(db, actorId, key, hash, cancellationToken);
        if (existing is not null) return existing;
        if (await db.Jobs.CountAsync(j => j.Status == ImportJobStatus.Queued, cancellationToken)
            >= options.QueueCapacity)
            throw Error("QUEUE_FULL", "The waiting queue is full.");
        var job = new JobEntity
        {
            Id = Guid.NewGuid(), SourceProfile = profile.Key, Operator = profile.Operator,
            Dataset = profile.Dataset, Discipline = profile.Discipline,
            MappingVersion = profile.MappingVersion, SelectionJson = profile.SelectionJson,
            Status = ImportJobStatus.Queued, ActorId = actorId, TraceId = traceId,
            SubmittedAtUtcTicks = now.UtcTicks, RetryOf = retryOf
        };
        db.Jobs.Add(job);
        db.IdempotencyKeys.Add(new IdempotencyEntity
        {
            Id = Guid.NewGuid(), ActorId = actorId, Key = key, RequestHash = hash, JobId = job.Id
        });
        Audit(db, job, retryOf is null ? "submitted" : "retried", actorId, null, now);
        return new JobSubmissionResult(ToJob(job), false);
    }

    private static async Task<JobSubmissionResult?> ExistingSubmissionAsync(NetUnifyDbContext db,
        string actorId, string key, string hash, CancellationToken cancellationToken)
    {
        var existing = await db.IdempotencyKeys.SingleOrDefaultAsync(
            k => k.ActorId == actorId && k.Key == key, cancellationToken);
        if (existing is null) return null;
        if (existing.RequestHash != hash)
            throw Error("IDEMPOTENCY_CONFLICT", "The key was already used for a different request.");
        return new JobSubmissionResult(ToJob(await db.Jobs.SingleAsync(
            j => j.Id == existing.JobId, cancellationToken)), true);
    }

    private static Task<WorkerSlotEntity> SlotAsync(NetUnifyDbContext db, CancellationToken cancellationToken) =>
        db.WorkerSlots.SingleAsync(s => s.Id == 1, cancellationToken);

    private async Task<(JobEntity? Job, WorkerSlotEntity Slot)> LiveClaimAsync(
        NetUnifyDbContext db, JobClaim claim, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(claim);
        var slot = await SlotAsync(db, cancellationToken);
        if (slot.JobId != claim.Job.JobId || slot.Token != claim.Token
            || slot.WorkerId != claim.WorkerId || slot.LeaseUntilUtcTicks is null
            || slot.LeaseUntilUtcTicks <= EffectiveTime(now).UtcTicks)
            return (null, slot);
        var job = await db.Jobs.SingleAsync(j => j.Id == slot.JobId, cancellationToken);
        return job.Status == ImportJobStatus.Running && job.ClaimToken == claim.Token
            ? (job, slot) : (null, slot);
    }

    private async Task<int> RecoverCoreAsync(NetUnifyDbContext db, WorkerSlotEntity slot,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = EffectiveTime(now);
        if (slot.JobId is null || slot.LeaseUntilUtcTicks > now.UtcTicks) return 0;
        if (slot.LeaseUntilUtcTicks is null)
            throw new InvalidOperationException("A claimed worker slot has no lease.");
        var job = await db.Jobs.SingleAsync(j => j.Id == slot.JobId, cancellationToken);
        if (job.Status != ImportJobStatus.Running || job.ClaimToken != slot.Token)
            throw new InvalidOperationException("The worker slot does not match the running job.");
        Finish(db, job, slot, ImportJobStatus.Failed, "interrupted", "system:recovery",
            now, "WORKER_INTERRUPTED");
        return 1;
    }

    private static void Finish(NetUnifyDbContext db, JobEntity job, WorkerSlotEntity slot,
        ImportJobStatus status, string eventType, string actor, DateTimeOffset now, string? errorCode = null)
    {
        job.Status = status;
        job.FinishedAtUtcTicks = now.UtcTicks;
        job.ErrorCode = errorCode;
        job.Revision++;
        slot.JobId = null;
        slot.Token = null;
        slot.WorkerId = null;
        slot.LeaseUntilUtcTicks = null;
        slot.Revision++;
        Audit(db, job, eventType, actor, ImportJobStatus.Running, now, errorCode);
    }

    private SnapshotEntity PreparePublication(NetUnifyDbContext db, JobEntity job,
        ImportResult result, SnapshotMetadata metadata, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(result.Assets);
        ArgumentNullException.ThrowIfNull(result.Quarantine);
        var profile = ImportSourceProfile.Get(job.SourceProfile);
        if (result.MappingVersion != job.MappingVersion || result.Read < 0
            || result.Read > profile.RecordLimit
            || result.Read != (long)result.Assets.Count + result.Quarantine.Count
            || (job.Read is not null && result.Read < job.Read)
            || (job.Accepted is not null && result.Assets.Count < job.Accepted)
            || (job.Quarantined is not null && result.Quarantine.Count < job.Quarantined))
            throw new ArgumentException("The result context or counts are inconsistent.", nameof(result));
        RequiredText(metadata.SourceDataset, 512, nameof(metadata.SourceDataset));
        if (job.Operator == "Stedin")
        {
            var prefix = job.Dataset + "/";
            if (!metadata.SourceDataset.StartsWith(prefix, StringComparison.Ordinal)
                || metadata.SourceDataset.Length != prefix.Length + 64
                || metadata.SourceDataset[prefix.Length..].Any(c => !char.IsAsciiHexDigitLower(c)))
                throw new ArgumentException("Stedin needs its exact lowercase SHA-256 dataset reference.");
        }
        else if (metadata.SourceDataset != job.Dataset)
            throw new ArgumentException("The concrete source dataset does not match the job.");
        RequireTime(metadata.RetrievedAt, job.StartedAtUtcTicks!.Value, nameof(metadata.RetrievedAt));
        if (metadata.RetrievedAt > now)
            throw new ArgumentException("Retrieval cannot occur after completion.");
        if (metadata.SourceDate > metadata.RetrievedAt)
            throw new ArgumentException("A source publication date cannot occur after retrieval.");
        ValidateQuality(metadata.Quality, result.Read);
        var snapshot = new SnapshotEntity
        {
            Id = Guid.NewGuid(), JobId = job.Id, SourceProfile = job.SourceProfile,
            MappingVersion = job.MappingVersion, SourceDataset = metadata.SourceDataset,
            RetrievedAtUtcTicks = metadata.RetrievedAt.UtcTicks,
            SourceDateUtcTicks = metadata.SourceDate?.UtcTicks, PublishedAtUtcTicks = now.UtcTicks,
            QualityJson = metadata.Quality is null ? null : JsonSerializer.Serialize(metadata.Quality)
        };
        var ids = new HashSet<Guid>();
        var sourceIds = new HashSet<string>(StringComparer.Ordinal);
        long bytes = 0;
        var writer = new WKBWriter();
        foreach (var asset in result.Assets)
        {
            if (asset is null || asset.JobId != job.Id || asset.AssetId == Guid.Empty
                || !ids.Add(asset.AssetId) || asset.Operator != job.Operator
                || asset.SourceDataset != metadata.SourceDataset || asset.Discipline != job.Discipline
                || asset.AssetType != "cable" || asset.VoltageClass != profile.VoltageClass
                || asset.VoltageKv is not null && (!double.IsFinite(asset.VoltageKv.Value)
                    || asset.VoltageKv <= 0))
                throw new ArgumentException("An asset does not match its result context.");
            RequiredText(asset.SourceRecordId, 256, nameof(asset.SourceRecordId));
            OptionalText(asset.Material, 128, nameof(asset.Material));
            if (!sourceIds.Add(asset.SourceRecordId))
                throw new ArgumentException("Accepted source IDs must be unique within the snapshot.");
            var geometry = asset.Geometry;
            if (geometry is null || geometry.SRID != 28992 || geometry.IsEmpty)
                throw new ArgumentException("An asset requires nonempty RD MultiLineString geometry.");
            for (var index = 0; index < geometry.NumGeometries; index++)
            {
                var coordinates = geometry.GetGeometryN(index).Coordinates;
                if (coordinates.Length < 2 || coordinates.Any(c => !double.IsFinite(c.X) || !double.IsFinite(c.Y))
                    || !coordinates.Any(c => !c.Equals2D(coordinates[0])))
                    throw new ArgumentException("The stored line structure is invalid.");
            }
            var wkb = writer.Write(geometry);
            bytes += wkb.Length;
            if (bytes > options.MaxResultGeometryBytes)
                throw new ArgumentException("The result exceeds the configured geometry byte limit.");
            var envelope = geometry.EnvelopeInternal;
            db.Assets.Add(new AssetEntity
            {
                Id = asset.AssetId, SnapshotId = snapshot.Id, JobId = job.Id,
                Operator = asset.Operator, SourceDataset = asset.SourceDataset,
                SourceRecordId = asset.SourceRecordId, MappingVersion = job.MappingVersion,
                Discipline = asset.Discipline, AssetType = asset.AssetType,
                VoltageClass = asset.VoltageClass, VoltageKv = asset.VoltageKv, Material = asset.Material,
                GeometryWkb = wkb, Srid = 28992, MinX = envelope.MinX, MinY = envelope.MinY,
                MaxX = envelope.MaxX, MaxY = envelope.MaxY
            });
        }
        foreach (var error in result.Quarantine)
        {
            if (error is null || error.JobId != job.Id || error.RecordNumber < 1)
                throw new ArgumentException("A quarantine record belongs to another job or has no physical number.");
            OptionalText(error.SourceRecordId, 256, nameof(error.SourceRecordId));
            RequiredText(error.ReasonCode, 64, nameof(error.ReasonCode));
            if (error.ReasonCode.Any(c => !(c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_')))
                throw new ArgumentException("Use a safe quarantine reason code.");
            db.Quarantine.Add(new QuarantineEntity
            {
                Id = Guid.NewGuid(), SnapshotId = snapshot.Id, JobId = job.Id,
                RecordNumber = error.RecordNumber, SourceRecordId = error.SourceRecordId,
                ReasonCode = error.ReasonCode
            });
        }
        db.Snapshots.Add(snapshot);
        return snapshot;
    }

    private static void ValidateQuality(ImportQualityCounters? quality, long read)
    {
        if (quality is null) return;
        long?[] values = [quality.SourceIdsPresent, quality.ExtraDuplicateOccurrences,
            quality.DuplicateRejectedRecords, quality.GeometriesUsable];
        if (values.Any(value => value is not null && (value < 0 || value > read))
            || quality.ExtraDuplicateOccurrences > quality.DuplicateRejectedRecords)
            throw new ArgumentException("Quality counters are outside the measured record range.");
    }

    private static void Audit(NetUnifyDbContext db, JobEntity job, string eventType,
        string actor, ImportJobStatus? fromStatus, DateTimeOffset now,
        string? errorCode = null, string? traceId = null) =>
        db.Audit.Add(new AuditEntity
        {
            Id = Guid.NewGuid(), JobId = job.Id, EventType = eventType, ActorId = actor,
            FromStatus = fromStatus, ToStatus = job.Status, AtUtcTicks = now.UtcTicks,
            ErrorCode = errorCode, TraceId = traceId ?? job.TraceId
        });

    internal static StoredImportJob ToJob(JobEntity j) => new(j.Id, j.SourceProfile,
        j.Operator, j.Dataset, j.Discipline, j.MappingVersion, j.SelectionJson, j.Status,
        j.ActorId, Time(j.SubmittedAtUtcTicks), OptionalTime(j.StartedAtUtcTicks),
        OptionalTime(j.FinishedAtUtcTicks), j.RetryOf, j.CancelRequested,
        j.Read, j.Accepted, j.Quarantined, j.CountsAreFinal, j.ErrorCode, j.Revision);
    private static JobClaim ToClaim(JobEntity job, WorkerSlotEntity slot) =>
        new(ToJob(job), slot.Token!.Value, slot.WorkerId!, Time(slot.LeaseUntilUtcTicks!.Value));
    private static DateTimeOffset Time(long ticks) => new(ticks, TimeSpan.Zero);
    private static DateTimeOffset? OptionalTime(long? ticks) => ticks is null ? null : Time(ticks.Value);
    private static JobStorageException Error(string code, string message) => new(code, message);
    private static string RequestHash(params object?[] values) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(values))));

    private static void ValidateActorAndKey(string actor, string key)
    {
        RequiredText(actor, 200, nameof(actor));
        RequiredText(key, 128, nameof(key));
        if (key.Any(c => c is < '!' or > '~'))
            throw new ArgumentException("Use visible ASCII for the idempotency key.", nameof(key));
    }

    private static void RequiredText(string? value, int maximum, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, name);
        if (value.Length > maximum || value.Any(char.IsControl))
            throw new ArgumentException("The value is too long or contains control characters.", name);
    }

    private static void OptionalText(string? value, int maximum, string name)
    {
        if (value is not null) RequiredText(value, maximum, name);
    }

    private static void RequireTime(DateTimeOffset value, long earliest, string name)
    {
        if (value.UtcTicks < earliest)
            throw new ArgumentOutOfRangeException(name, "A transition cannot precede the previous state.");
    }
}

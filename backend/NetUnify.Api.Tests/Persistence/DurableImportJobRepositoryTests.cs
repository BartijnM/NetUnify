using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;
using NetUnify.Api.Models;
using NetUnify.Api.Persistence;
using static NetUnify.Api.Tests.Persistence.PersistenceFixture;

namespace NetUnify.Api.Tests.Persistence;

public sealed class DurableImportJobRepositoryTests
{
    [Fact]
    public async Task SqliteRunsTheProviderContract()
    {
        await using var db = await CreateAsync();
        await StorageProviderContract.RunAsync(db);
    }

    [SqlServerStorageFact]
    public async Task SqlServerRunsTheSameProviderContract()
    {
        await using var db = await CreateAsync(sqlServerConnection:
            Environment.GetEnvironmentVariable("NETUNIFY_SQLSERVER_TEST_CONNECTION"));
        await StorageProviderContract.RunAsync(db);
    }

    [Theory]
    [InlineData("Sqlite")]
    [InlineData("SqlServer")]
    public void MigrationsMatchTheirProviderAndCurrentModel(string provider)
    {
        var options = new JobStorageOptions
        {
            Provider = provider,
            ConnectionString = provider == "Sqlite" ? "Data Source=:memory:"
                : "Server=localhost;Database=NetUnifyDesign;Integrated Security=true;TrustServerCertificate=true"
        };
        using var context = new JobDbContextFactory(options).CreateDbContext();
        var migrations = context.Database.GetMigrations().ToList();
        Assert.NotEmpty(migrations);
        Assert.All(migrations, migration => Assert.Contains(provider, migration));
        Assert.False(context.Database.HasPendingModelChanges());
        var script = context.GetService<IMigrator>().GenerateScript(
            options: provider == "SqlServer" ? MigrationsSqlGenerationOptions.Idempotent
                : MigrationsSqlGenerationOptions.Default);
        Assert.Contains("ImportJobs", script);
        Assert.Contains("DatasetSnapshots", script);
        Assert.Contains("WorkerSlots", script);
        Assert.Contains("LocalUsers", script);
        if (provider == "SqlServer")
        {
            Assert.Contains("Latin1_General_100_BIN2", script);
            Assert.Contains("IF NOT EXISTS", script);
        }
    }

    [Fact]
    public async Task MigrationsCanBeAppliedAgainWithoutReseedingTheSlot()
    {
        await using var db = await CreateAsync();
        await db.Factory.MigrateAsync();
        await using var context = db.Factory.CreateDbContext();
        Assert.Empty(await context.Database.GetPendingMigrationsAsync());
        Assert.Equal(1, await context.WorkerSlots.CountAsync());
    }

    [Theory]
    [InlineData("liander-lv-sample")]
    [InlineData("enexis-mv-sample")]
    [InlineData("stedin-mv-sample")]
    public async Task ResultRoundTripsWithGeometryContextAndUnknownQuality(string profile)
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync(profile);
        var result = Result(claim);
        Assert.Equal(JobCompletionOutcome.Succeeded, await db.Repository.CompleteAsync(
            claim, result, Metadata(claim), FinishAt(claim)));
        var fresh = new EfImportJobRepository(new JobDbContextFactory(db.Options), db.Options, db.Clock);
        var stored = await fresh.GetResultAsync(claim.Job.JobId);
        Assert.NotNull(stored);
        Assert.Equal(result.JobId, stored.JobId);
        Assert.Equal(result.MappingVersion, stored.MappingVersion);
        Assert.Equal(2, stored.Read);
        var asset = Assert.Single(stored.Assets);
        Assert.True(result.Assets[0].Geometry.EqualsExact(asset.Geometry));
        Assert.Equal(28992, asset.Geometry.SRID);
        Assert.Equal(Dataset(claim), asset.SourceDataset);
        Assert.Null(asset.Material);
        Assert.Null(asset.VoltageKv);
        Assert.Equal(11, Assert.Single(stored.Quarantine).RecordNumber);
        var job = (await fresh.GetJobAsync(claim.Job.JobId))!;
        Assert.Equal(ImportJobStatus.Succeeded, job.Status);
        Assert.Equal(2, job.Read);
        Assert.Equal(1, job.Accepted);
        Assert.Equal(1, job.Quarantined);
        Assert.True(job.CountsAreFinal);
        Assert.Equal(TimeSpan.Zero, job.FinishedAt!.Value.Offset);
        var snapshot = Assert.Single(await fresh.GetPublishedSnapshotsAsync());
        Assert.Equal(claim.Job.JobId, snapshot.JobId);
        Assert.Equal(Dataset(claim), snapshot.SourceDataset);
        Assert.Null(snapshot.SourceDate);
        Assert.Null(snapshot.Quality);
        await using var context = db.Factory.CreateDbContext();
        var row = await context.Assets.SingleAsync();
        Assert.Equal(28992, row.Srid);
        Assert.True(row.MinX < row.MaxX && row.MinY < row.MaxY);
        Assert.NotEmpty(row.GeometryWkb);
    }

    [Fact]
    public async Task EmptySuccessfulImportIsAvailableAndPublishesASnapshot()
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync();
        var empty = new ImportResult(claim.Job.JobId, claim.Job.MappingVersion, 0, [], []);
        Assert.Equal(JobCompletionOutcome.Succeeded, await db.Repository.CompleteAsync(
            claim, empty, Metadata(claim), FinishAt(claim)));
        var result = await db.Repository.GetResultAsync(claim.Job.JobId);
        Assert.NotNull(result);
        Assert.Empty(result.Assets);
        Assert.Empty(result.Quarantine);
        Assert.Equal(0, result.Read);
        Assert.Single(await db.Repository.GetPublishedSnapshotsAsync());
    }

    [Fact]
    public async Task IdempotencyWorksWhenQueueIsFullAndConflictsRollBack()
    {
        await using var db = await CreateAsync(queueCapacity: 1);
        var first = await db.SubmitAsync("same-key");
        var repeated = await db.SubmitAsync("same-key");
        Assert.True(repeated.Reused);
        Assert.Equal(first.Job.JobId, repeated.Job.JobId);
        var full = await Assert.ThrowsAsync<JobStorageException>(() => db.SubmitAsync("new-key"));
        Assert.Equal("QUEUE_FULL", full.Code);
        var conflict = await Assert.ThrowsAsync<JobStorageException>(() =>
            db.SubmitAsync("same-key", "enexis-mv-sample"));
        Assert.Equal("IDEMPOTENCY_CONFLICT", conflict.Code);
        await using var context = db.Factory.CreateDbContext();
        Assert.Equal(1, await context.Jobs.CountAsync());
        Assert.Equal(1, await context.IdempotencyKeys.CountAsync());
        Assert.Equal(1, await context.Audit.CountAsync());
    }

    [Fact]
    public async Task ConcurrentDuplicateSubmissionsCreateOneJobAndOneAuditEvent()
    {
        await using var db = await CreateAsync(queueCapacity: 1);
        var attempts = Enumerable.Range(0, 16).Select(_ => Task.Run(() =>
            new EfImportJobRepository(new JobDbContextFactory(db.Options), db.Options, db.Clock)
                .SubmitAsync(new JobSubmission("liander-lv-sample", db.Actor, "duplicate"), Now))).ToArray();
        var results = await Task.WhenAll(attempts);
        Assert.Single(results.Select(r => r.Job.JobId).Distinct());
        Assert.Equal(1, results.Count(r => !r.Reused));
        await using var context = db.Factory.CreateDbContext();
        Assert.Equal(1, await context.Jobs.CountAsync());
        Assert.Equal(1, await context.Audit.CountAsync());
    }

    [Fact]
    public async Task ConcurrentSubmissionsCannotExceedDatabaseQueueCapacity()
    {
        await using var db = await CreateAsync(queueCapacity: 3);
        var attempts = Enumerable.Range(0, 16).Select(index => Task.Run(async () =>
        {
            try
            {
                await db.SubmitAsync("queue-" + index);
                return true;
            }
            catch (JobStorageException exception) when (exception.Code == "QUEUE_FULL") { return false; }
        })).ToArray();
        var results = await Task.WhenAll(attempts);
        Assert.Equal(3, results.Count(v => v));
        Assert.Equal(13, results.Count(v => !v));
        await using var context = db.Factory.CreateDbContext();
        Assert.Equal(3, await context.Jobs.CountAsync());
        Assert.Equal(3, await context.IdempotencyKeys.CountAsync());
    }

    [Fact]
    public async Task ActorAndKeyComparisonAreCaseSensitive()
    {
        await using var db = await CreateAsync();
        var a = await db.Repository.SubmitAsync(new("liander-lv-sample", "Actor", "Key"), Now);
        var b = await db.Repository.SubmitAsync(new("liander-lv-sample", "actor", "Key"), Now);
        var c = await db.Repository.SubmitAsync(new("liander-lv-sample", "Actor", "key"), Now);
        Assert.Equal(3, new[] { a.Job.JobId, b.Job.JobId, c.Job.JobId }.Distinct().Count());
    }

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("line\nbreak")]
    [InlineData("é")]
    public async Task InvalidIdempotencyKeyDoesNotCreateRows(string key)
    {
        await using var db = await CreateAsync();
        await Assert.ThrowsAnyAsync<ArgumentException>(() => db.SubmitAsync(key));
        Assert.Empty(await db.Repository.GetJobsAsync());
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("LIANDER-LV-SAMPLE")]
    public async Task UnsupportedProfileDoesNotCreateRows(string profile)
    {
        await using var db = await CreateAsync();
        var error = await Assert.ThrowsAsync<JobStorageException>(() => db.SubmitAsync(profile: profile));
        Assert.Equal("SOURCE_UNAVAILABLE", error.Code);
        Assert.Empty(await db.Repository.GetJobsAsync());
    }

    [Fact]
    public async Task UnsupportedMappingDoesNotCreateRows()
    {
        await using var db = await CreateAsync();
        var error = await Assert.ThrowsAsync<JobStorageException>(() =>
            db.Repository.SubmitAsync(new("liander-lv-sample", db.Actor, "key", "old"), Now));
        Assert.Equal("MAPPING_VERSION_UNSUPPORTED", error.Code);
        Assert.Empty(await db.Repository.GetJobsAsync());
    }

    [Theory]
    [InlineData(ImportJobStatus.Failed)]
    [InlineData(ImportJobStatus.Cancelled)]
    public async Task RetryCreatesOneNewAttemptAndPreservesPreviousAttempt(ImportJobStatus status)
    {
        await using var db = await CreateAsync();
        var previous = await db.SubmitAsync();
        if (status == ImportJobStatus.Failed)
        {
            var claim = (await db.Repository.TryClaimAsync(previous.Job.JobId, "worker", Now))!;
            Assert.True(await db.Repository.FailAsync(claim, "SOURCE_HTTP_ERROR", Now.AddSeconds(2)));
        }
        else await db.Repository.RequestCancellationAsync(previous.Job.JobId, db.Actor, Now.AddSeconds(2));
        var retry = await db.Repository.RetryAsync(previous.Job.JobId, db.Actor, "retry", Now.AddSeconds(3));
        var repeat = await db.Repository.RetryAsync(previous.Job.JobId, db.Actor, "retry", Now.AddSeconds(4));
        Assert.Equal(retry.Job.JobId, repeat.Job.JobId);
        Assert.True(repeat.Reused);
        Assert.NotEqual(previous.Job.JobId, retry.Job.JobId);
        Assert.Equal(previous.Job.JobId, retry.Job.RetryOf);
        Assert.Equal(previous.Job.SelectionJson, retry.Job.SelectionJson);
        Assert.Equal(previous.Job.MappingVersion, retry.Job.MappingVersion);
        Assert.Equal(ImportJobStatus.Queued, retry.Job.Status);
        Assert.Null(retry.Job.StartedAt);
        Assert.Null(retry.Job.FinishedAt);
        Assert.Null(retry.Job.Read);
        Assert.Equal(status, (await db.Repository.GetJobAsync(previous.Job.JobId))!.Status);
    }

    [Theory]
    [InlineData(ImportJobStatus.Queued)]
    [InlineData(ImportJobStatus.Running)]
    [InlineData(ImportJobStatus.Succeeded)]
    public async Task RetryOfOtherStatusesIsRejected(ImportJobStatus status)
    {
        await using var db = await CreateAsync();
        var previous = await db.SubmitAsync();
        if (status != ImportJobStatus.Queued)
        {
            var claim = (await db.Repository.TryClaimAsync(previous.Job.JobId, "worker", Now))!;
            if (status == ImportJobStatus.Succeeded)
                await db.Repository.CompleteAsync(claim, Result(claim), Metadata(claim), FinishAt(claim));
        }
        var error = await Assert.ThrowsAsync<JobStorageException>(() =>
            db.Repository.RetryAsync(previous.Job.JobId, db.Actor, "retry", Now.AddSeconds(3)));
        Assert.Equal("INVALID_JOB_STATE", error.Code);
        Assert.Single(await db.Repository.GetJobsAsync());
    }

    [Fact]
    public async Task ConcurrentClaimsAcrossFactoriesHaveOnlyOneWinner()
    {
        await using var db = await CreateAsync();
        var job = await db.SubmitAsync();
        var tasks = Enumerable.Range(0, 16).Select(index => Task.Run(() =>
            new EfImportJobRepository(new JobDbContextFactory(db.Options), db.Options, db.Clock)
                .TryClaimAsync(job.Job.JobId, "worker:" + index, Now))).ToArray();
        var results = await Task.WhenAll(tasks);
        Assert.Equal(1, results.Count(c => c is not null));
        Assert.Equal(ImportJobStatus.Running, (await db.Repository.GetJobAsync(job.Job.JobId))!.Status);
    }

    [Fact]
    public async Task OneGlobalSlotBlocksOtherJobsUntilReleased()
    {
        await using var db = await CreateAsync();
        var first = await db.ClaimAsync();
        var second = await db.SubmitAsync();
        Assert.Null(await db.Repository.TryClaimAsync(second.Job.JobId, "other", Now));
        Assert.True(await db.Repository.FailAsync(first, "IMPORT_FAILED", Now.AddSeconds(2)));
        Assert.NotNull(await db.Repository.TryClaimAsync(second.Job.JobId, "other", Now.AddSeconds(3)));
    }

    [Fact]
    public async Task ClaimNextUsesSubmissionTimeAndDoesNotStartFutureJobs()
    {
        await using var db = await CreateAsync();
        var future = await db.SubmitAsync(at: Now.AddSeconds(5));
        var due = await db.SubmitAsync(at: Now);
        var claim = await db.Repository.TryClaimNextAsync("worker", Now.AddSeconds(1));
        Assert.NotNull(claim);
        Assert.Equal(due.Job.JobId, claim.Job.JobId);
        await db.Repository.FailAsync(claim, "IMPORT_FAILED", Now.AddSeconds(2));
        Assert.Null(await db.Repository.TryClaimNextAsync("worker", Now.AddSeconds(3)));
        Assert.Equal(future.Job.JobId, (await db.Repository.TryClaimNextAsync("worker", Now.AddSeconds(5)))!.Job.JobId);
    }

    [Fact]
    public async Task HeartbeatExtendsLeaseAndCannotShortenIt()
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync();
        Assert.True(await db.Repository.HeartbeatAsync(claim, Now.AddSeconds(60)));
        Assert.True(await db.Repository.HeartbeatAsync(claim, Now.AddSeconds(10)));
        Assert.Equal(0, await db.Repository.RecoverExpiredAsync(claim.LeaseUntil));
        await using var context = db.Factory.CreateDbContext();
        Assert.Equal(Now.AddSeconds(150).UtcTicks, (await context.WorkerSlots.SingleAsync()).LeaseUntilUtcTicks);
        Assert.True(await db.Repository.HeartbeatAsync(claim, Now.AddSeconds(100)));
    }

    [Fact]
    public async Task ExpiredOrForgedClaimsCannotMutateOrPublish()
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync();
        var forged = claim with { Token = Guid.NewGuid() };
        Assert.False(await db.Repository.HeartbeatAsync(forged, Now));
        Assert.False(await db.Repository.FailAsync(forged, "IMPORT_FAILED", Now));
        Assert.Equal(JobCompletionOutcome.ClaimLost, await db.Repository.CompleteAsync(
            forged, Result(forged), Metadata(forged), FinishAt(forged)));
        Assert.False(await db.Repository.HeartbeatAsync(claim, claim.LeaseUntil));
        Assert.Equal(1, await db.Repository.RecoverExpiredAsync(claim.LeaseUntil));
        Assert.Equal(0, await db.Repository.RecoverExpiredAsync(claim.LeaseUntil));
        Assert.False(await db.Repository.UpdateProgressAsync(claim, 1, 1, 0, claim.LeaseUntil));
        Assert.False(await db.Repository.FailAsync(claim, "IMPORT_FAILED", claim.LeaseUntil));
        Assert.False(await db.Repository.AcknowledgeCancellationAsync(claim, claim.LeaseUntil));
        Assert.Equal(JobCompletionOutcome.ClaimLost, await db.Repository.CompleteAsync(
            claim, Result(claim), Metadata(claim), claim.LeaseUntil));
        Assert.Null(await db.Repository.GetResultAsync(claim.Job.JobId));
        Assert.Equal("WORKER_INTERRUPTED", (await db.Repository.GetJobAsync(claim.Job.JobId))!.ErrorCode);
    }

    [Fact]
    public async Task ClaimNextRecoversExpiredSlotBeforeClaimingAnotherJob()
    {
        await using var db = await CreateAsync();
        var expired = await db.ClaimAsync();
        var next = await db.SubmitAsync(at: Now.AddSeconds(1));
        var claim = await db.Repository.TryClaimNextAsync("new-worker", expired.LeaseUntil);
        Assert.NotNull(claim);
        Assert.Equal(next.Job.JobId, claim.Job.JobId);
        Assert.NotEqual(expired.Token, claim.Token);
        Assert.Equal(ImportJobStatus.Failed, (await db.Repository.GetJobAsync(expired.Job.JobId))!.Status);
    }

    [Fact]
    public async Task CancellationIsARequestUntilTheWorkerAcknowledgesStopping()
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync();
        var requested = await db.Repository.RequestCancellationAsync(claim.Job.JobId, db.Actor, Now.AddSeconds(1));
        Assert.Equal(ImportJobStatus.Running, requested!.Status);
        Assert.True(requested.CancelRequested);
        Assert.Null(requested.FinishedAt);
        await db.Repository.RequestCancellationAsync(claim.Job.JobId, db.Actor, Now.AddSeconds(1));
        Assert.True(await db.Repository.AcknowledgeCancellationAsync(claim, Now.AddSeconds(2)));
        var done = (await db.Repository.GetJobAsync(claim.Job.JobId))!;
        Assert.Equal(ImportJobStatus.Cancelled, done.Status);
        Assert.False(done.CountsAreFinal);
        Assert.Null(await db.Repository.GetResultAsync(done.JobId));
        Assert.Equal(1, (await db.Repository.GetAuditAsync(done.JobId))
            .Count(e => e.EventType == "cancellation-requested"));
    }

    [Fact]
    public async Task QueuedCancellationHasNoStartTimeAndReleasesQueueCapacity()
    {
        await using var db = await CreateAsync(queueCapacity: 1);
        var first = await db.SubmitAsync();
        var cancelled = await db.Repository.RequestCancellationAsync(first.Job.JobId, db.Actor, Now);
        Assert.Equal(ImportJobStatus.Cancelled, cancelled!.Status);
        Assert.Null(cancelled.StartedAt);
        Assert.Equal(Now, cancelled.FinishedAt);
        var repeated = await db.Repository.RequestCancellationAsync(first.Job.JobId, db.Actor, Now);
        Assert.Equal(cancelled.Revision, repeated!.Revision);
        Assert.NotNull(await db.SubmitAsync());
        Assert.Null(await db.Repository.RequestCancellationAsync(Guid.NewGuid(), db.Actor, Now));
    }

    [Fact]
    public async Task CancelBeforePublicationWinsAndPreservesPreviousPublication()
    {
        await using var db = await CreateAsync();
        var first = await db.ClaimAsync();
        await db.Repository.CompleteAsync(first, Result(first), Metadata(first), FinishAt(first));
        var second = await db.ClaimAsync(at: Now.AddSeconds(5));
        await db.Repository.RequestCancellationAsync(second.Job.JobId, db.Actor, Now.AddSeconds(6));
        Assert.Equal(JobCompletionOutcome.Cancelled, await db.Repository.CompleteAsync(
            second, Result(second), Metadata(second), FinishAt(second)));
        Assert.Equal(first.Job.JobId, Assert.Single(await db.Repository.GetPublishedSnapshotsAsync()).JobId);
        Assert.Null(await db.Repository.GetResultAsync(second.Job.JobId));
    }

    [Fact]
    public async Task CancelAndPublishRaceHasOneConsistentOutcome()
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync();
        var complete = Task.Run(() => db.Repository.CompleteAsync(claim,
            Result(claim), Metadata(claim), FinishAt(claim)));
        var cancel = Task.Run(async () =>
        {
            try
            {
                await db.Repository.RequestCancellationAsync(claim.Job.JobId, db.Actor, Now.AddSeconds(1));
                return (string?)null;
            }
            catch (JobStorageException error) { return error.Code; }
        });
        await Task.WhenAll(complete, cancel);
        var completeOutcome = await complete;
        var cancellationError = await cancel;
        var job = (await db.Repository.GetJobAsync(claim.Job.JobId))!;
        if (job.Status == ImportJobStatus.Succeeded)
        {
            Assert.Equal(JobCompletionOutcome.Succeeded, completeOutcome);
            Assert.Equal("CANCEL_TOO_LATE", cancellationError);
            Assert.Single(await db.Repository.GetPublishedSnapshotsAsync());
        }
        else
        {
            Assert.Equal(ImportJobStatus.Cancelled, job.Status);
            Assert.Equal(JobCompletionOutcome.Cancelled, completeOutcome);
            Assert.Null(cancellationError);
            Assert.Empty(await db.Repository.GetPublishedSnapshotsAsync());
        }
    }

    [Fact]
    public async Task FailureRetainsProvisionalCountsAndPreviousPublication()
    {
        await using var db = await CreateAsync();
        var first = await db.ClaimAsync();
        await db.Repository.CompleteAsync(first, Result(first), Metadata(first), FinishAt(first));
        var second = await db.ClaimAsync(at: Now.AddSeconds(5));
        Assert.True(await db.Repository.UpdateProgressAsync(second, 2, 1, 0, Now.AddSeconds(6)));
        Assert.True(await db.Repository.FailAsync(second, "SOURCE_HTTP_ERROR", Now.AddSeconds(7)));
        var job = (await db.Repository.GetJobAsync(second.Job.JobId))!;
        Assert.Equal(ImportJobStatus.Failed, job.Status);
        Assert.Equal(2, job.Read);
        Assert.Equal(1, job.Accepted);
        Assert.Equal(0, job.Quarantined);
        Assert.False(job.CountsAreFinal);
        Assert.Equal(first.Job.JobId, Assert.Single(await db.Repository.GetPublishedSnapshotsAsync()).JobId);
        var error = await Assert.ThrowsAsync<JobStorageException>(() =>
            db.Repository.RequestCancellationAsync(job.JobId, db.Actor, Now.AddSeconds(8)));
        Assert.Equal("CANCEL_TOO_LATE", error.Code);
    }

    [Fact]
    public async Task ProgressCannotDecreaseOrExceedMeasuredReadCount()
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync();
        Assert.True(await db.Repository.UpdateProgressAsync(claim, 2, 1, 0, Now.AddSeconds(1)));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            db.Repository.UpdateProgressAsync(claim, 1, 1, 0, Now.AddSeconds(2)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            db.Repository.UpdateProgressAsync(claim, 2, 2, 1, Now.AddSeconds(2)));
        Assert.Equal(2, (await db.Repository.GetJobAsync(claim.Job.JobId))!.Read);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            db.Repository.FailAsync(claim, "raw exception and secret", Now.AddSeconds(2)));
    }

    [Theory]
    [InlineData("counts")]
    [InlineData("negative-count")]
    [InlineData("mapping")]
    [InlineData("asset-job")]
    [InlineData("quarantine-job")]
    [InlineData("source-dataset")]
    [InlineData("operator")]
    [InlineData("srid")]
    [InlineData("geometry")]
    [InlineData("nan")]
    [InlineData("voltage")]
    [InlineData("source-id")]
    [InlineData("null-assets")]
    [InlineData("null-quarantine")]
    [InlineData("unsafe-error")]
    [InlineData("foreign-result-job")]
    [InlineData("duplicate-source")]
    [InlineData("duplicate-asset")]
    public async Task InvalidResultsLeaveNoPartialPublication(string scenario)
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync();
        var result = Result(claim);
        var asset = result.Assets[0];
        result = scenario switch
        {
            "counts" => result with { Read = 0 },
            "negative-count" => result with { Read = -1 },
            "mapping" => result with { MappingVersion = "wrong" },
            "asset-job" => result with { Assets = [asset with { JobId = Guid.NewGuid() }] },
            "quarantine-job" => result with { Quarantine = [result.Quarantine[0] with { JobId = Guid.NewGuid() }] },
            "source-dataset" => result with { Assets = [asset with { SourceDataset = "wrong" }] },
            "operator" => result with { Assets = [asset with { Operator = "Enexis" }] },
            "voltage" => result with { Assets = [asset with { VoltageKv = double.NaN }] },
            "source-id" => result with { Assets = [asset with { SourceRecordId = "" }] },
            "null-assets" => result with { Assets = null! },
            "null-quarantine" => result with { Quarantine = null! },
            "unsafe-error" => result with { Quarantine = [result.Quarantine[0] with { ReasonCode = "secret / stack trace" }] },
            "foreign-result-job" => result with { JobId = Guid.NewGuid() },
            "duplicate-source" => result with { Read = 3, Assets = [asset, asset with { AssetId = Guid.NewGuid() }] },
            "duplicate-asset" => result with { Read = 3, Assets = [asset, asset with { SourceRecordId = "3" }] },
            _ => result
        };
        if (scenario == "srid") asset.Geometry.SRID = 4326;
        if (scenario == "geometry")
            result = result with { Assets = [asset with { Geometry = asset.Geometry.Factory.CreateMultiLineString([]) }] };
        if (scenario == "nan")
            ((LineString)asset.Geometry.GetGeometryN(0)).CoordinateSequence.SetOrdinate(0, Ordinate.X, double.NaN);
        await Assert.ThrowsAnyAsync<ArgumentException>(() => db.Repository.CompleteAsync(
            claim, result, Metadata(claim), FinishAt(claim)));
        Assert.Equal(ImportJobStatus.Running, (await db.Repository.GetJobAsync(claim.Job.JobId))!.Status);
        Assert.Null(await db.Repository.GetResultAsync(claim.Job.JobId));
        Assert.Empty(await db.Repository.GetPublishedSnapshotsAsync());
        await using var context = db.Factory.CreateDbContext();
        Assert.Equal(0, await context.Assets.CountAsync());
        Assert.Equal(0, await context.Snapshots.CountAsync());
        Assert.DoesNotContain(await db.Repository.GetAuditAsync(claim.Job.JobId), e => e.EventType == "published");
    }

    [Theory]
    [InlineData("dataset")]
    [InlineData("before-start")]
    [InlineData("after-finish")]
    [InlineData("quality")]
    [InlineData("future-source-date")]
    public async Task InvalidSnapshotMetadataDoesNotPublish(string scenario)
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync("stedin-mv-sample");
        var metadata = Metadata(claim);
        metadata = scenario switch
        {
            "dataset" => metadata with { SourceDataset = claim.Job.Dataset + "/" + new string('A', 64) },
            "before-start" => metadata with { RetrievedAt = Now.AddTicks(-1) },
            "after-finish" => metadata with { RetrievedAt = FinishAt(claim).AddTicks(1) },
            "quality" => metadata with { Quality = new ImportQualityCounters(SourceIdsPresent: 3) },
            "future-source-date" => metadata with { SourceDate = FinishAt(claim) },
            _ => metadata
        };
        await Assert.ThrowsAnyAsync<ArgumentException>(() => db.Repository.CompleteAsync(
            claim, Result(claim), metadata, FinishAt(claim)));
        Assert.Empty(await db.Repository.GetPublishedSnapshotsAsync());
        Assert.Equal(ImportJobStatus.Running, (await db.Repository.GetJobAsync(claim.Job.JobId))!.Status);
    }

    [Fact]
    public async Task InvalidFinishTimeDoesNotConsumeClaim()
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => db.Repository.CompleteAsync(
            claim, Result(claim), Metadata(claim), Now.AddTicks(-1)));
        Assert.Null(await db.Repository.GetResultAsync(claim.Job.JobId));
        Assert.Equal(JobCompletionOutcome.Succeeded, await db.Repository.CompleteAsync(
            claim, Result(claim), Metadata(claim), FinishAt(claim)));
    }

    [Fact]
    public async Task DatabaseConstraintFailureRollsBackStatusResultsPointerAndAudit()
    {
        await using var db = await CreateAsync();
        var first = await db.ClaimAsync();
        var firstResult = Result(first);
        await db.Repository.CompleteAsync(first, firstResult, Metadata(first), FinishAt(first));
        var second = await db.ClaimAsync(at: Now.AddSeconds(5));
        var result = Result(second);
        var invalid = result with { Assets = [result.Assets[0] with { AssetId = firstResult.Assets[0].AssetId }] };
        await Assert.ThrowsAsync<DbUpdateException>(() => db.Repository.CompleteAsync(
            second, invalid, Metadata(second), FinishAt(second)));
        Assert.Equal(ImportJobStatus.Running, (await db.Repository.GetJobAsync(second.Job.JobId))!.Status);
        Assert.Equal(first.Job.JobId, Assert.Single(await db.Repository.GetPublishedSnapshotsAsync()).JobId);
        Assert.Null(await db.Repository.GetResultAsync(second.Job.JobId));
        Assert.DoesNotContain(await db.Repository.GetAuditAsync(second.Job.JobId), e => e.EventType == "published");
        Assert.Equal(JobCompletionOutcome.Succeeded, await db.Repository.CompleteAsync(
            second, result, Metadata(second), FinishAt(second)));
    }

    [Fact]
    public async Task ConcurrentCompletionPublishesOneResultAndOneAuditEvent()
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync();
        var results = Enumerable.Range(0, 12).Select(_ => Result(claim)).ToArray();
        var tasks = results.Select(result => Task.Run(() =>
            new EfImportJobRepository(new JobDbContextFactory(db.Options), db.Options, db.Clock)
                .CompleteAsync(claim, result, Metadata(claim), FinishAt(claim)))).ToArray();
        var outcomes = await Task.WhenAll(tasks);
        Assert.Equal(1, outcomes.Count(o => o == JobCompletionOutcome.Succeeded));
        Assert.Equal(11, outcomes.Count(o => o == JobCompletionOutcome.AlreadyCompleted));
        var winner = Array.FindIndex(outcomes, o => o == JobCompletionOutcome.Succeeded);
        var stored = (await db.Repository.GetResultAsync(claim.Job.JobId))!;
        Assert.Equal(results[winner].Assets[0].AssetId, stored.Assets[0].AssetId);
        Assert.Equal(1, (await db.Repository.GetAuditAsync(claim.Job.JobId)).Count(e => e.EventType == "published"));
        await using var context = db.Factory.CreateDbContext();
        Assert.Equal(1, await context.Snapshots.CountAsync());
    }

    [Fact]
    public async Task ReturnedGeometryCannotMutatePersistedHistory()
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync();
        var result = Result(claim);
        await db.Repository.CompleteAsync(claim, result, Metadata(claim), FinishAt(claim));
        ((LineString)result.Assets[0].Geometry.GetGeometryN(0)).CoordinateSequence.SetOrdinate(0, Ordinate.X, 999999);
        var read = (await db.Repository.GetResultAsync(claim.Job.JobId))!;
        Assert.NotEqual(999999, read.Assets[0].Geometry.Coordinate.X);
        ((LineString)read.Assets[0].Geometry.GetGeometryN(0)).CoordinateSequence.SetOrdinate(0, Ordinate.X, -999999);
        Assert.NotEqual(-999999, (await db.Repository.GetResultAsync(claim.Job.JobId))!.Assets[0].Geometry.Coordinate.X);
        var next = await db.ClaimAsync(at: Now.AddSeconds(5));
        await db.Repository.CompleteAsync(next, Result(next), Metadata(next), FinishAt(next));
        Assert.Equal(next.Job.JobId, Assert.Single(await db.Repository.GetPublishedSnapshotsAsync()).JobId);
        Assert.NotNull(await db.Repository.GetResultAsync(claim.Job.JobId));
    }

    [Fact]
    public async Task QualityCountersAreStoredWithoutInventingUnknownValues()
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync();
        var quality = new ImportQualityCounters(2, null, null, 1);
        await db.Repository.CompleteAsync(claim, Result(claim), Metadata(claim, quality), FinishAt(claim));
        Assert.Equal(quality, Assert.Single(await db.Repository.GetPublishedSnapshotsAsync()).Quality);
    }

    [Fact]
    public async Task GeometryByteLimitIsEnforcedBeforePublication()
    {
        await using var db = await CreateAsync(maxGeometryBytes: 1024);
        var claim = await db.ClaimAsync();
        var result = Result(claim);
        var geometryFactory = result.Assets[0].Geometry.Factory;
        var line = geometryFactory.CreateLineString(Enumerable.Range(0, 200)
            .Select(i => new Coordinate(210650 + i, 467800 + i)).ToArray());
        result = result with { Assets = [result.Assets[0] with
        {
            Geometry = geometryFactory.CreateMultiLineString([line])
        }] };
        await Assert.ThrowsAsync<ArgumentException>(() => db.Repository.CompleteAsync(
            claim, result, Metadata(claim), FinishAt(claim)));
        Assert.Empty(await db.Repository.GetPublishedSnapshotsAsync());
    }

    [Theory]
    [InlineData("liander-lv-sample", 101)]
    [InlineData("enexis-mv-sample", 101)]
    [InlineData("stedin-mv-sample", 4)]
    public async Task SourceRecordLimitsAreEnforced(string profile, int read)
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync(profile);
        var errors = Enumerable.Range(1, read)
            .Select(i => new QuarantineRecord(claim.Job.JobId, i, null, "SOURCE_ID_MISSING")).ToArray();
        var result = new ImportResult(claim.Job.JobId, claim.Job.MappingVersion, read, [], errors);
        await Assert.ThrowsAsync<ArgumentException>(() => db.Repository.CompleteAsync(
            claim, result, Metadata(claim), FinishAt(claim)));
        Assert.Empty(await db.Repository.GetPublishedSnapshotsAsync());
    }

    [Fact]
    public async Task PreCancelledOperationDoesNotCreateAJob()
    {
        await using var db = await CreateAsync();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => db.Repository.SubmitAsync(
            new("liander-lv-sample", db.Actor, "cancelled"), Now, cancellation.Token));
        Assert.Empty(await db.Repository.GetJobsAsync());
    }

    [Fact]
    public async Task NewApplicationProcessCanReadCommittedJobAndPublication()
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync();
        await db.Repository.CompleteAsync(claim, Result(claim), Metadata(claim), FinishAt(claim));
        var info = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = AppContext.BaseDirectory
        };
        info.ArgumentList.Add(typeof(Asset).Assembly.Location);
        info.ArgumentList.Add("--storage-action=check");
        info.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        info.Environment["Storage__Provider"] = db.Options.Provider;
        info.Environment["Storage__ConnectionString"] = db.Options.ConnectionString;
        using var process = Process.Start(info)!;
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch { process.Kill(entireProcessTree: true); throw; }
        var output = await outputTask;
        var errors = await errorTask;
        Assert.True(process.ExitCode == 0, output + errors);
        var line = Assert.Single(output.Split('\n'),
            s => s.StartsWith("StorageCheck:", StringComparison.Ordinal));
        using var json = JsonDocument.Parse(line["StorageCheck:".Length..]);
        Assert.Equal(1, json.RootElement.GetProperty("jobCount").GetInt64());
        Assert.Equal(1, json.RootElement.GetProperty("publishedSnapshotCount").GetInt64());
        Assert.Equal(0, json.RootElement.GetProperty("pendingMigrations").GetInt32());
    }
    [Fact]
    public async Task ClockExpiryOverridesAnOldTimestampSuppliedBeforeDatabaseWait()
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync();
        db.Clock.Set(claim.LeaseUntil);
        Assert.False(await db.Repository.HeartbeatAsync(claim, Now.AddSeconds(2)));
        Assert.False(await db.Repository.FailAsync(claim, "IMPORT_FAILED", Now.AddSeconds(2)));
        Assert.Equal(JobCompletionOutcome.ClaimLost, await db.Repository.CompleteAsync(
            claim, Result(claim), Metadata(claim), FinishAt(claim)));
        Assert.Equal(1, await db.Repository.RecoverExpiredAsync(Now.AddSeconds(2)));
        Assert.Null(await db.Repository.GetResultAsync(claim.Job.JobId));
    }

    [Fact]
    public async Task ExpiryDuringPublicationRollsBackPreparedRowsAndPointer()
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync();
        var repository = new EfImportJobRepository(db.Factory, db.Options,
            new ExpiringPublicationClock(Now, claim.LeaseUntil));
        Assert.Equal(JobCompletionOutcome.ClaimLost, await repository.CompleteAsync(
            claim, Result(claim), Metadata(claim), FinishAt(claim)));
        Assert.Equal(ImportJobStatus.Running, (await db.Repository.GetJobAsync(claim.Job.JobId))!.Status);
        Assert.Null(await db.Repository.GetResultAsync(claim.Job.JobId));
        Assert.Empty(await db.Repository.GetPublishedSnapshotsAsync());
        await using var context = db.Factory.CreateDbContext();
        Assert.Equal(0, await context.Assets.CountAsync());
        Assert.Equal(0, await context.Snapshots.CountAsync());
    }

    private sealed class ExpiringPublicationClock(
        DateTimeOffset initial, DateTimeOffset expires) : TimeProvider
    {
        private int _reads;
        public override DateTimeOffset GetUtcNow() =>
            Interlocked.Increment(ref _reads) == 1 ? initial : expires;
    }

    [Fact]
    public async Task CancellationUsesCurrentTimeWhenAClaimStartedAfterRequestTimestamp()
    {
        await using var db = await CreateAsync();
        var job = await db.SubmitAsync();
        db.Clock.Set(Now.AddSeconds(5));
        var claim = await db.Repository.TryClaimAsync(job.Job.JobId, "worker", Now);
        Assert.NotNull(claim);
        Assert.Equal(Now.AddSeconds(5), claim.Job.StartedAt);
        var cancelled = await db.Repository.RequestCancellationAsync(job.Job.JobId, db.Actor, Now.AddSeconds(1));
        Assert.True(cancelled!.CancelRequested);
        Assert.Equal(ImportJobStatus.Running, cancelled.Status);
        Assert.True(await db.Repository.AcknowledgeCancellationAsync(claim, Now.AddSeconds(6)));
    }

    [Fact]
    public async Task RetryUsesCurrentTimeWhenPreviousAttemptFinishedDuringRequestWait()
    {
        await using var db = await CreateAsync();
        var claim = await db.ClaimAsync();
        await db.Repository.FailAsync(claim, "IMPORT_FAILED", Now.AddSeconds(2));
        db.Clock.Set(Now.AddSeconds(5));
        var retry = await db.Repository.RetryAsync(claim.Job.JobId, db.Actor, "retry", Now.AddSeconds(1));
        Assert.Equal(Now.AddSeconds(5), retry.Job.SubmittedAt);
        Assert.Equal(claim.Job.JobId, retry.Job.RetryOf);
    }

}

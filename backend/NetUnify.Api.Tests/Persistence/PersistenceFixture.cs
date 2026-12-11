using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using NetUnify.Api.Models;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Tests.Persistence;

public sealed class PersistenceFixture : IAsyncDisposable
{
    public static readonly DateTimeOffset Now = new(2026, 12, 10, 10, 0, 0, TimeSpan.Zero);
    public JobStorageOptions Options { get; }
    public JobDbContextFactory Factory { get; }
    public string Actor { get; } = "test:" + Guid.NewGuid().ToString("N");
    public ManualStorageTimeProvider Clock { get; } = new(Now);
    public EfImportJobRepository Repository => new(Factory, Options, Clock);
    private readonly string? _directory;

    private PersistenceFixture(JobStorageOptions options, string? directory)
    {
        Options = options;
        Factory = new JobDbContextFactory(options);
        _directory = directory;
    }

    public static async Task<PersistenceFixture> CreateAsync(int queueCapacity = 10,
        int maxGeometryBytes = 16 * 1024 * 1024, string? sqlServerConnection = null)
    {
        string? directory = null;
        JobStorageOptions options;
        if (sqlServerConnection is null)
        {
            directory = Path.Combine(Path.GetTempPath(), "NetUnify.Persistence.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            options = new JobStorageOptions
            {
                Provider = "Sqlite",
                ConnectionString = new SqliteConnectionStringBuilder
                {
                    DataSource = Path.Combine(directory, "jobs.db"),
                    ForeignKeys = true, Pooling = false, DefaultTimeout = 30
                }.ToString(),
                QueueCapacity = queueCapacity,
                MaxResultGeometryBytes = maxGeometryBytes
            };
        }
        else
        {
            var connection = new SqlConnectionStringBuilder(sqlServerConnection);
            if (!connection.InitialCatalog.StartsWith("NetUnifyTests_", StringComparison.Ordinal))
                throw new InvalidOperationException("SQL tests require a dedicated NetUnifyTests_* database.");
            options = new JobStorageOptions
            {
                Provider = "SqlServer", ConnectionString = sqlServerConnection,
                QueueCapacity = queueCapacity, MaxResultGeometryBytes = maxGeometryBytes
            };
        }
        var fixture = new PersistenceFixture(options, directory);
        try
        {
            await fixture.Factory.MigrateAsync();
            return fixture;
        }
        catch
        {
            await fixture.DisposeAsync();
            throw;
        }
    }

    /// <summary>Standaardgebied voor gebiedsprofielen in tests: 1 × 2 km rond de testlijnen bij (100000, 450000).</summary>
    public static readonly RdArea TestArea = RdArea.Create(99500, 449000, 100500, 451000);

    public Task<JobSubmissionResult> SubmitAsync(string? key = null,
        string profile = "liander-lv-sample", DateTimeOffset? at = null, RdArea? area = null) =>
        Repository.SubmitAsync(new JobSubmission(profile, Actor, key ?? Guid.NewGuid().ToString("N"),
            Area: area ?? (ImportSourceProfile.Get(profile).AreaSelection ? TestArea : null)), at ?? Now);

    public async Task<JobClaim> ClaimAsync(string profile = "liander-lv-sample",
        DateTimeOffset? at = null, RdArea? area = null)
    {
        var job = await SubmitAsync(profile: profile, at: at, area: area);
        return (await Repository.TryClaimAsync(job.Job.JobId, "worker:test", at ?? Now))!;
    }

    public static DateTimeOffset FinishAt(JobClaim claim) => claim.Job.StartedAt!.Value.AddSeconds(2);
    public static string Dataset(JobClaim claim) => claim.Job.Dataset
        + (claim.Job.Operator == "Stedin" ? "/" + new string('a', 64) : "");

    public static SnapshotMetadata Metadata(JobClaim claim, ImportQualityCounters? quality = null) =>
        new(Dataset(claim), claim.Job.StartedAt!.Value.AddSeconds(1), Quality: quality);

    public static ImportResult Result(JobClaim claim)
    {
        var factory = new GeometryFactory(new PrecisionModel(), 28992);
        var x = claim.Job.Operator == "Enexis" ? 252500d : 210650d;
        var y = claim.Job.Operator == "Enexis" ? 608250d : 467800d;
        var geometry = factory.CreateMultiLineString(new[]
        {
            factory.CreateLineString(new[] { new Coordinate(x, y), new Coordinate(x + 10, y + 10) }),
            factory.CreateLineString(new[] { new Coordinate(x + 30, y + 30), new Coordinate(x + 20, y + 20) })
        });
        var asset = new Asset(Guid.NewGuid(), claim.Job.Operator, Dataset(claim),
            claim.Job.Operator == "Stedin" ? "1:239753" : "1", "electricity", "cable",
            claim.Job.Operator == "Liander" ? "LV" : "MV", null, null, geometry, claim.Job.JobId);
        return new ImportResult(claim.Job.JobId, claim.Job.MappingVersion, 2, new[] { asset },
            new[] { new QuarantineRecord(claim.Job.JobId, 11,
                claim.Job.Operator == "Stedin" ? "11:239753" : "2", "GEOMETRY_PATHS_MISSING") });
    }

    public ValueTask DisposeAsync()
    {
        if (_directory is not null && Directory.Exists(_directory))
        {
            var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "NetUnify.Persistence.Tests"))
                + Path.DirectorySeparatorChar;
            if (!Path.GetFullPath(_directory).StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Unexpected test cleanup directory.");
            foreach (var file in Directory.GetFiles(_directory)) File.Delete(file);
            Directory.Delete(_directory);
        }
        return ValueTask.CompletedTask;
    }
}

public sealed class SqlServerStorageFactAttribute : FactAttribute
{
    public SqlServerStorageFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("NETUNIFY_SQLSERVER_TEST_CONNECTION")))
            Skip = "SQL Server is not configured. Set NETUNIFY_SQLSERVER_TEST_CONNECTION to a dedicated NetUnifyTests_* database.";
    }
}

public static class StorageProviderContract
{
    public static async Task RunAsync(PersistenceFixture fixture)
    {
        var repository = fixture.Repository;
        var submission = new JobSubmission("liander-lv-sample", fixture.Actor, Guid.NewGuid().ToString("N"));
        var first = await repository.SubmitAsync(submission, PersistenceFixture.Now);
        var repeat = await fixture.Repository.SubmitAsync(submission, PersistenceFixture.Now);
        Assert.Equal(first.Job.JobId, repeat.Job.JobId);
        Assert.True(repeat.Reused);

        var claim = await repository.TryClaimAsync(first.Job.JobId, "contract:worker", PersistenceFixture.Now);
        Assert.NotNull(claim);
        Assert.Null(await fixture.Repository.TryClaimAsync(first.Job.JobId, "other:worker", PersistenceFixture.Now));
        var result = PersistenceFixture.Result(claim);
        Assert.Equal(JobCompletionOutcome.Succeeded, await repository.CompleteAsync(claim, result,
            PersistenceFixture.Metadata(claim), PersistenceFixture.FinishAt(claim)));
        Assert.Equal(ImportJobStatus.Succeeded, (await fixture.Repository.GetJobAsync(first.Job.JobId))!.Status);
        Assert.Equal(2, (await fixture.Repository.GetResultAsync(first.Job.JobId))!.Read);

        var publications = await repository.GetPublishedSnapshotsAsync();
        var published = Assert.Single(publications, p => p.SourceProfile == "liander-lv-sample");
        Assert.Equal(first.Job.JobId, published.JobId);

        var cancelled = await fixture.ClaimAsync(at: PersistenceFixture.Now.AddSeconds(5));
        await repository.RequestCancellationAsync(cancelled.Job.JobId, fixture.Actor,
            PersistenceFixture.Now.AddSeconds(6));
        Assert.Equal(JobCompletionOutcome.Cancelled, await repository.CompleteAsync(cancelled,
            PersistenceFixture.Result(cancelled), PersistenceFixture.Metadata(cancelled),
            PersistenceFixture.FinishAt(cancelled)));
        Assert.Equal(first.Job.JobId, (await repository.GetPublishedSnapshotsAsync())
            .Single(p => p.SourceProfile == "liander-lv-sample").JobId);

        var retry = await repository.RetryAsync(cancelled.Job.JobId, fixture.Actor,
            Guid.NewGuid().ToString("N"), PersistenceFixture.Now.AddSeconds(8));
        Assert.Equal(cancelled.Job.JobId, retry.Job.RetryOf);
        var retryClaim = await repository.TryClaimAsync(retry.Job.JobId, "contract:retry",
            PersistenceFixture.Now.AddSeconds(9));
        Assert.NotNull(retryClaim);
        Assert.True(await repository.FailAsync(retryClaim, "SOURCE_HTTP_ERROR",
            PersistenceFixture.Now.AddSeconds(10)));

        var expired = await fixture.ClaimAsync(at: PersistenceFixture.Now.AddSeconds(20));
        Assert.Equal(1, await repository.RecoverExpiredAsync(expired.LeaseUntil));
        Assert.False(await repository.HeartbeatAsync(expired, expired.LeaseUntil));
        Assert.Equal(JobCompletionOutcome.ClaimLost, await repository.CompleteAsync(expired,
            PersistenceFixture.Result(expired), PersistenceFixture.Metadata(expired), expired.LeaseUntil));
        Assert.Equal("WORKER_INTERRUPTED", (await repository.GetJobAsync(expired.Job.JobId))!.ErrorCode);
        Assert.Contains(await repository.GetAuditAsync(first.Job.JobId), a => a.EventType == "published");

        var key = Guid.NewGuid().ToString("N");
        var upper = await repository.SubmitAsync(new JobSubmission("liander-lv-sample", fixture.Actor, key + "A"),
            PersistenceFixture.Now);
        var lower = await repository.SubmitAsync(new JobSubmission("liander-lv-sample", fixture.Actor, key + "a"),
            PersistenceFixture.Now);
        Assert.NotEqual(upper.Job.JobId, lower.Job.JobId);
        await repository.RequestCancellationAsync(upper.Job.JobId, fixture.Actor, PersistenceFixture.Now);
        await repository.RequestCancellationAsync(lower.Job.JobId, fixture.Actor, PersistenceFixture.Now);
    }
}

public sealed class ManualStorageTimeProvider(DateTimeOffset initial) : TimeProvider
{
    private long _ticks = initial.UtcTicks;
    public void Set(DateTimeOffset now) => Interlocked.Exchange(ref _ticks, now.UtcTicks);
    public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);
}

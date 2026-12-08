using NetTopologySuite.Geometries;
using NetUnify.Api.Models;
using NetUnify.Api.Services;
using NetUnify.Api.Storage;

namespace NetUnify.Api.Tests;

public sealed class ImportJobResultTests
{
    private static readonly DateTimeOffset SubmittedAt =
        new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset StartedAt =
        SubmittedAt.AddMinutes(1);

    private static readonly DateTimeOffset FinishedAt =
        SubmittedAt.AddMinutes(2);

    [Fact]
    public void CompleteStoresResultAndClosesJobWithUtcFinishTime()
    {
        var (service, job) = RunningJob();
        var result = Result(job.JobId);
        var finishedAt = FinishedAt.ToOffset(TimeSpan.FromHours(2));

        Assert.Null(service.GetResult(job.JobId));

        Assert.True(service.TryComplete(result, finishedAt));

        Assert.Same(result, service.GetResult(job.JobId));
        Assert.Equal(ImportJobStatus.Succeeded, job.Status);
        Assert.Equal(
            (DateTimeOffset?)FinishedAt,
            job.FinishedAt);
        Assert.Equal(TimeSpan.Zero, job.FinishedAt!.Value.Offset);
        Assert.Equal((DateTimeOffset?)StartedAt, job.StartedAt);
    }

    [Fact]
    public void EmptyResultCanCompleteAJob()
    {
        var (service, job) = RunningJob();
        var result = new ImportResult(
            job.JobId,
            "liander-lv-v1",
            0,
            Array.Empty<Asset>(),
            Array.Empty<QuarantineRecord>());

        Assert.True(service.TryComplete(result, FinishedAt));

        Assert.Same(result, service.GetResult(job.JobId));
        Assert.Equal(ImportJobStatus.Succeeded, job.Status);
    }

    [Fact]
    public void UnknownJobCannotReceiveAResult()
    {
        var (service, _) = RunningJob();
        var unknownId = Guid.NewGuid();

        Assert.False(service.TryComplete(Result(unknownId), FinishedAt));
        Assert.Null(service.GetResult(unknownId));
    }

    [Theory]
    [InlineData(ImportJobStatus.Queued)]
    [InlineData(ImportJobStatus.Succeeded)]
    [InlineData(ImportJobStatus.Failed)]
    [InlineData(ImportJobStatus.Cancelled)]
    public void NonRunningJobCannotReceiveAResult(ImportJobStatus status)
    {
        var service = new ImportJobService(new InMemoryImportJobStore());
        var job = service.Create(
            "Liander", "Liander_Open_Data_Elektra/112", SubmittedAt);

        if (status != ImportJobStatus.Queued)
        {
            service.TryStart(job.JobId, StartedAt);
        }

        switch (status)
        {
            case ImportJobStatus.Succeeded:
                job.Succeed(FinishedAt);
                break;
            case ImportJobStatus.Failed:
                job.Fail(FinishedAt);
                break;
            case ImportJobStatus.Cancelled:
                job.Cancel(FinishedAt);
                break;
        }

        var originalStart = job.StartedAt;
        var originalFinish = job.FinishedAt;

        Assert.False(service.TryComplete(
            Result(job.JobId), FinishedAt.AddMinutes(1)));

        Assert.Equal(status, job.Status);
        Assert.Equal(originalStart, job.StartedAt);
        Assert.Equal(originalFinish, job.FinishedAt);
        Assert.Null(service.GetResult(job.JobId));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    [InlineData(3)]
    public void InvalidCountsDoNotCloseJobOrStoreResult(int read)
    {
        var (service, job) = RunningJob();
        var validResult = Result(job.JobId);
        var invalidResult = validResult with { Read = read };

        Assert.Throws<ArgumentException>(() =>
            service.TryComplete(invalidResult, FinishedAt));

        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.Null(job.FinishedAt);
        Assert.Null(service.GetResult(job.JobId));

        Assert.True(service.TryComplete(validResult, FinishedAt));
        Assert.Same(validResult, service.GetResult(job.JobId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RecordsFromAnotherJobAreRejected(bool wrongAsset)
    {
        var (service, job) = RunningJob();
        var result = Result(job.JobId);
        var otherJobId = Guid.NewGuid();

        if (wrongAsset)
        {
            result = result with
            {
                Assets = new[]
                {
                    result.Assets[0] with { JobId = otherJobId }
                }
            };
        }
        else
        {
            result = result with
            {
                Quarantine = new[]
                {
                    result.Quarantine[0] with { JobId = otherJobId }
                }
            };
        }

        Assert.Throws<ArgumentException>(() =>
            service.TryComplete(result, FinishedAt));

        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.Null(job.FinishedAt);
        Assert.Null(service.GetResult(job.JobId));
    }

    [Fact]
    public void InvalidFinishTimeDoesNotStoreResult()
    {
        var (service, job) = RunningJob();
        var result = Result(job.JobId);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            service.TryComplete(result, StartedAt.AddTicks(-1)));

        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.Null(job.FinishedAt);
        Assert.Null(service.GetResult(job.JobId));

        Assert.True(service.TryComplete(result, StartedAt));
        Assert.Same(result, service.GetResult(job.JobId));
        Assert.Equal((DateTimeOffset?)StartedAt, job.FinishedAt);
    }

    [Fact]
    public void SecondCompletionPreservesOriginalResultAndFinishTime()
    {
        var (service, job) = RunningJob();
        var original = Result(job.JobId);
        var replacement = original with { MappingVersion = "replacement" };

        Assert.True(service.TryComplete(original, FinishedAt));
        Assert.False(service.TryComplete(
            replacement, FinishedAt.AddMinutes(1)));

        Assert.Same(original, service.GetResult(job.JobId));
        Assert.Equal(ImportJobStatus.Succeeded, job.Status);
        Assert.Equal((DateTimeOffset?)FinishedAt, job.FinishedAt);
    }

    [Fact]
    public async Task ConcurrentCompletionsStoreOnlyTheWinningResult()
    {
        var store = new InMemoryImportJobStore();
        var services = new[]
        {
            new ImportJobService(store),
            new ImportJobService(store)
        };

        var job = services[0].Create(
            "Liander", "Liander_Open_Data_Elektra/112", SubmittedAt);

        Assert.True(services[0].TryStart(job.JobId, StartedAt));

        var template = Result(job.JobId);
        var candidates = Enumerable.Range(0, 32)
            .Select(index => template with
            {
                MappingVersion = $"attempt-{index}"
            })
            .ToArray();

        var attempts = Enumerable.Range(0, candidates.Length)
            .Select(index => Task.Run(() =>
                services[index % services.Length]
                    .TryComplete(candidates[index], FinishedAt)))
            .ToArray();

        var accepted = await Task.WhenAll(attempts);

        Assert.Equal(1, accepted.Count(value => value));
        Assert.Equal(31, accepted.Count(value => !value));

        var winner = Array.FindIndex(accepted, value => value);

        Assert.Same(candidates[winner], services[0].GetResult(job.JobId));
        Assert.Equal(ImportJobStatus.Succeeded, job.Status);
        Assert.Equal((DateTimeOffset?)FinishedAt, job.FinishedAt);
    }

    [Fact]
    public void NullResultIsRejectedWithoutClosingJob()
    {
        var (service, job) = RunningJob();

        Assert.Throws<ArgumentNullException>(() =>
            service.TryComplete(null!, FinishedAt));

        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.Null(job.FinishedAt);
        Assert.Null(service.GetResult(job.JobId));
    }

    private static (ImportJobService Service, ImportJob Job) RunningJob()
    {
        var service = new ImportJobService(new InMemoryImportJobStore());
        var job = service.Create(
            "Liander", "Liander_Open_Data_Elektra/112", SubmittedAt);

        Assert.True(service.TryStart(job.JobId, StartedAt));

        return (service, job);
    }

    private static ImportResult Result(Guid jobId)
    {
        var factory = new GeometryFactory(new PrecisionModel(), 28992);
        var line = factory.CreateLineString(new[]
        {
            new Coordinate(210650, 467800),
            new Coordinate(210660, 467810)
        });

        var asset = new Asset(
            AssetId: Guid.NewGuid(),
            Operator: "Liander",
            SourceDataset: "Liander_Open_Data_Elektra/112",
            SourceRecordId: "1",
            Discipline: "electricity",
            AssetType: "cable",
            VoltageClass: "LV",
            VoltageKv: null,
            Material: null,
            Geometry: factory.CreateMultiLineString(new[] { line }),
            JobId: jobId);

        var error = new QuarantineRecord(
            jobId, 2, "2", "GEOMETRY_PATHS_MISSING");

        return new ImportResult(
            jobId,
            "liander-lv-v1",
            2,
            new[] { asset },
            new[] { error });
    }
}
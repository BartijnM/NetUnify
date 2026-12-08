using NetUnify.Api.Models;
using NetUnify.Api.Services;
using NetUnify.Api.Storage;

namespace NetUnify.Api.Tests;

public sealed class ImportJobClaimTests
{
    private static readonly DateTimeOffset SubmittedAt =
        new(2026, 12, 8, 10, 0, 0, TimeSpan.FromHours(1));

    [Fact]
    public void QueuedJobCanBeClaimedWithUtcStartTime()
    {
        var store = new InMemoryImportJobStore();
        var job = new ImportJob("Liander", "dataset", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);
        store.TryAdd(job);

        Assert.True(store.TryStart(job.JobId, startedAt));

        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.True(job.StartedAt.HasValue);
        Assert.Equal(startedAt.ToUniversalTime(), job.StartedAt.Value);
        Assert.Equal(TimeSpan.Zero, job.StartedAt.Value.Offset);
        Assert.Null(job.FinishedAt);
        Assert.Same(job, store.GetById(job.JobId));
    }

    [Fact]
    public void UnknownJobCannotBeClaimed()
    {
        var service = new ImportJobService(new InMemoryImportJobStore());

        Assert.False(service.TryStart(Guid.NewGuid(), SubmittedAt));
    }

    [Fact]
    public void SecondClaimIsRejectedAndPreservesStartTime()
    {
        var service = new ImportJobService(new InMemoryImportJobStore());
        var job = service.Create("Liander", "dataset", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);

        Assert.True(service.TryStart(job.JobId, startedAt));
        Assert.False(service.TryStart(
            job.JobId, startedAt.AddMinutes(1)));

        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.Equal(
            (DateTimeOffset?)startedAt.ToUniversalTime(),
            job.StartedAt);
        Assert.Null(job.FinishedAt);
    }

    [Fact]
    public void InvalidStartTimeDoesNotConsumeClaim()
    {
        var service = new ImportJobService(new InMemoryImportJobStore());
        var job = service.Create("Liander", "dataset", SubmittedAt);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            service.TryStart(job.JobId, SubmittedAt.AddTicks(-1)));

        Assert.Equal(ImportJobStatus.Queued, job.Status);
        Assert.Null(job.StartedAt);
        Assert.Null(job.FinishedAt);

        Assert.True(service.TryStart(job.JobId, SubmittedAt));

        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.Equal(
            (DateTimeOffset?)SubmittedAt.ToUniversalTime(),
            job.StartedAt);
    }

    [Theory]
    [InlineData(ImportJobStatus.Succeeded)]
    [InlineData(ImportJobStatus.Failed)]
    [InlineData(ImportJobStatus.Cancelled)]
    public void CompletedJobCannotBeClaimed(ImportJobStatus finalStatus)
    {
        var service = new ImportJobService(new InMemoryImportJobStore());
        var job = service.Create("Liander", "dataset", SubmittedAt);
        var finishedAt = SubmittedAt.AddMinutes(2);

        if (finalStatus == ImportJobStatus.Cancelled)
        {
            job.Cancel(finishedAt);
        }
        else
        {
            service.TryStart(job.JobId, SubmittedAt.AddMinutes(1));

            if (finalStatus == ImportJobStatus.Succeeded)
            {
                job.Succeed(finishedAt);
            }
            else
            {
                job.Fail(finishedAt);
            }
        }

        var originalStart = job.StartedAt;
        var originalFinish = job.FinishedAt;

        Assert.False(service.TryStart(
            job.JobId, finishedAt.AddMinutes(1)));

        Assert.Equal(finalStatus, job.Status);
        Assert.Equal(originalStart, job.StartedAt);
        Assert.Equal(originalFinish, job.FinishedAt);
    }

    [Fact]
    public async Task ConcurrentClaimsAcrossServicesAcceptOnlyOne()
    {
        var store = new InMemoryImportJobStore();
        var services = new[]
        {
            new ImportJobService(store),
            new ImportJobService(store)
        };

        var job = services[0].Create(
            "Liander", "dataset", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);

        var attempts = Enumerable.Range(0, 32)
            .Select(index => Task.Run(() =>
                services[index % services.Length]
                    .TryStart(job.JobId, startedAt)))
            .ToArray();

        var results = await Task.WhenAll(attempts);

        Assert.Equal(1, results.Count(claimed => claimed));
        Assert.Equal(31, results.Count(claimed => !claimed));
        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.Equal(
            (DateTimeOffset?)startedAt.ToUniversalTime(),
            job.StartedAt);
        Assert.Null(job.FinishedAt);
    }

    [Fact]
    public void DifferentJobsCanEachBeClaimed()
    {
        var service = new ImportJobService(new InMemoryImportJobStore());
        var first = service.Create("Liander", "dataset", SubmittedAt);
        var second = service.Create("Enexis", "other", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);

        Assert.True(service.TryStart(first.JobId, startedAt));
        Assert.True(service.TryStart(second.JobId, startedAt));

        Assert.Equal(ImportJobStatus.Running, first.Status);
        Assert.Equal(ImportJobStatus.Running, second.Status);
    }
}
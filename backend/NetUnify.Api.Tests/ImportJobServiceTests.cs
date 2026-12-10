using NetUnify.Api.Models;
using NetUnify.Api.Services;
using NetUnify.Api.Storage;

namespace NetUnify.Api.Tests;

public sealed class ImportJobServiceTests
{
    private static readonly DateTimeOffset SubmittedAt =
        new(2026, 12, 8, 10, 0, 0, TimeSpan.FromHours(1));

    [Fact]
    public void NullStoreIsRejected()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new ImportJobService(null!));
    }

    [Fact]
    public void CreateReturnsStoredQueuedJob()
    {
        var store = new InMemoryImportJobStore();
        var service = new ImportJobService(store);

        var job = service.Create("Liander", "dataset", SubmittedAt);

        Assert.Same(job, store.GetById(job.JobId));
        Assert.Same(job, service.GetById(job.JobId));
        Assert.Equal(ImportJobStatus.Queued, job.Status);
        Assert.Equal("Liander", job.Operator);
        Assert.Equal("dataset", job.Dataset);
        Assert.Equal(SubmittedAt.ToUniversalTime(), job.SubmittedAt);
        Assert.Equal(TimeSpan.Zero, job.SubmittedAt.Offset);
        Assert.Null(job.StartedAt);
        Assert.Null(job.FinishedAt);
        Assert.Null(job.RetryOf);
    }

    [Fact]
    public void UnknownJobReturnsNull()
    {
        var store = new InMemoryImportJobStore();
        var service = new ImportJobService(store);
        service.Create("Liander", "dataset", SubmittedAt);

        Assert.Null(service.GetById(Guid.NewGuid()));
    }

    [Fact]
    public void ServiceInstancesCanUseTheSameStore()
    {
        var store = new InMemoryImportJobStore();
        var firstService = new ImportJobService(store);
        var secondService = new ImportJobService(store);

        var job = firstService.Create(
            "Liander", "dataset", SubmittedAt);

        Assert.Same(job, secondService.GetById(job.JobId));
    }

    [Fact]
    public void SeparateCreatesWithSameInputProduceSeparateJobs()
    {
        var store = new InMemoryImportJobStore();
        var service = new ImportJobService(store);

        var first = service.Create("Liander", "dataset", SubmittedAt);
        var second = service.Create("Liander", "dataset", SubmittedAt);

        Assert.NotEqual(first.JobId, second.JobId);
        Assert.Same(first, service.GetById(first.JobId));
        Assert.Same(second, service.GetById(second.JobId));
    }

    [Fact]
    public void InvalidCreateIsRejectedAndExistingJobIsPreserved()
    {
        var store = new InMemoryImportJobStore();
        var service = new ImportJobService(store);
        var existing = service.Create(
            "Liander", "dataset", SubmittedAt);

        Assert.Throws<ArgumentException>(() =>
            service.Create("   ", "dataset", SubmittedAt));

        Assert.Same(existing, service.GetById(existing.JobId));
        Assert.Equal(ImportJobStatus.Queued, existing.Status);
    }
}
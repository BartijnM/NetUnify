using NetUnify.Api.Models;
using NetUnify.Api.Storage;

namespace NetUnify.Api.Tests;

public sealed class InMemoryImportJobStoreTests
{
    private static readonly DateTimeOffset SubmittedAt =
        new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void JobCanBeStoredAndRetrievedWithoutAddingItTwice()
    {
        var store = new InMemoryImportJobStore();
        var job = new ImportJob("Liander", "dataset", SubmittedAt);

        Assert.True(store.TryAdd(job));
        Assert.False(store.TryAdd(job));
        Assert.Same(job, store.GetById(job.JobId));
    }

    [Fact]
    public void UnknownJobReturnsNull()
    {
        var store = new InMemoryImportJobStore();
        var job = new ImportJob("Liander", "dataset", SubmittedAt);
        store.TryAdd(job);

        Assert.Null(store.GetById(Guid.NewGuid()));
        Assert.Null(store.GetById(Guid.Empty));
    }

    [Fact]
    public void NullJobIsRejected()
    {
        var store = new InMemoryImportJobStore();

        Assert.Throws<ArgumentNullException>(() =>
            store.TryAdd(null!));
    }

    [Fact]
    public void DifferentJobsAreStoredSeparately()
    {
        var store = new InMemoryImportJobStore();
        var first = new ImportJob("Liander", "dataset", SubmittedAt);
        var second = new ImportJob("Enexis", "other", SubmittedAt);

        Assert.True(store.TryAdd(first));
        Assert.True(store.TryAdd(second));

        Assert.Same(first, store.GetById(first.JobId));
        Assert.Same(second, store.GetById(second.JobId));
    }

    [Fact]
    public async Task ConcurrentAddsOfSameJobAcceptOnlyOne()
    {
        var store = new InMemoryImportJobStore();
        var job = new ImportJob("Liander", "dataset", SubmittedAt);

        var attempts = Enumerable.Range(0, 32)
            .Select(_ => Task.Run(() => store.TryAdd(job)))
            .ToArray();

        var results = await Task.WhenAll(attempts);

        Assert.Equal(1, results.Count(added => added));
        Assert.Equal(31, results.Count(added => !added));
        Assert.Same(job, store.GetById(job.JobId));
    }
}
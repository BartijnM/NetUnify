using NetUnify.Api.Models;

namespace NetUnify.Api.Tests;

public sealed class ImportJobTests
{
    private static readonly DateTimeOffset SubmittedAt =
        new(2026, 12, 8, 10, 0, 0, TimeSpan.FromHours(1));

    [Fact]
    public void NewJobIsQueuedWithUniqueIdAndUtcSubmissionTime()
    {
        var job = new ImportJob(" Liander ", " dataset ", SubmittedAt);
        var otherJob = new ImportJob("Liander", "dataset", SubmittedAt);

        Assert.NotEqual(Guid.Empty, job.JobId);
        Assert.NotEqual(job.JobId, otherJob.JobId);
        Assert.Equal("Liander", job.Operator);
        Assert.Equal("dataset", job.Dataset);
        Assert.Equal(ImportJobStatus.Queued, job.Status);
        Assert.Null(job.StartedAt);
        Assert.Equal(SubmittedAt.ToUniversalTime(), job.SubmittedAt);
        Assert.Equal(TimeSpan.Zero, job.SubmittedAt.Offset);
    }

    [Theory]
    [InlineData(null, "dataset")]
    [InlineData("", "dataset")]
    [InlineData("   ", "dataset")]
    [InlineData("Liander", null)]
    [InlineData("Liander", "")]
    [InlineData("Liander", "   ")]
    public void MissingSourceInformationIsRejected(
        string? operatorName,
        string? dataset)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            new ImportJob(operatorName!, dataset!, SubmittedAt));
    }

    [Fact]
    public void StartChangesStatusAndStoresUtcStartTime()
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);

        job.Start(startedAt);

        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.True(job.StartedAt.HasValue);
        Assert.Equal(
            startedAt.ToUniversalTime(),
            job.StartedAt.Value);
        Assert.Equal(TimeSpan.Zero, job.StartedAt.Value.Offset);
    }

    [Fact]
    public void SecondStartIsRejectedAndPreservesOriginalStartTime()
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);
        var firstStart = SubmittedAt.AddMinutes(1);

        job.Start(firstStart);

        Assert.Throws<InvalidOperationException>(() =>
            job.Start(firstStart.AddMinutes(1)));

        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.Equal(
            (DateTimeOffset?)firstStart.ToUniversalTime(),
            job.StartedAt);
    }

    [Fact]
    public void StartBeforeSubmissionIsRejectedAndJobCanStillStart()
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            job.Start(SubmittedAt.AddTicks(-1)));

        Assert.Equal(ImportJobStatus.Queued, job.Status);
        Assert.Null(job.StartedAt);

        job.Start(SubmittedAt);

        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.Equal(
            (DateTimeOffset?)SubmittedAt.ToUniversalTime(),
            job.StartedAt);
    }
}
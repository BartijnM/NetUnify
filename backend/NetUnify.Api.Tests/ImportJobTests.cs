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
    [Fact]
    public void RunningJobCanSucceedWithUtcFinishTime()
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);
        var finishedAt = startedAt.AddMinutes(1);

        job.Start(startedAt);
        Assert.Null(job.FinishedAt);

        job.Succeed(finishedAt);

        Assert.Equal(ImportJobStatus.Succeeded, job.Status);
        Assert.True(job.FinishedAt.HasValue);
        Assert.Equal(
            finishedAt.ToUniversalTime(),
            job.FinishedAt.Value);
        Assert.Equal(TimeSpan.Zero, job.FinishedAt.Value.Offset);
        Assert.Equal(
            (DateTimeOffset?)startedAt.ToUniversalTime(),
            job.StartedAt);
    }

    [Fact]
    public void QueuedJobCannotSucceed()
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);

        Assert.Throws<InvalidOperationException>(() =>
            job.Succeed(SubmittedAt.AddMinutes(1)));

        Assert.Equal(ImportJobStatus.Queued, job.Status);
        Assert.Null(job.StartedAt);
        Assert.Null(job.FinishedAt);
    }

    [Fact]
    public void FinishBeforeStartIsRejectedAndJobCanStillSucceed()
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);

        job.Start(startedAt);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            job.Succeed(startedAt.AddTicks(-1)));

        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.Null(job.FinishedAt);
        Assert.Equal(
            (DateTimeOffset?)startedAt.ToUniversalTime(),
            job.StartedAt);

        job.Succeed(startedAt);

        Assert.Equal(ImportJobStatus.Succeeded, job.Status);
        Assert.Equal(
            (DateTimeOffset?)startedAt.ToUniversalTime(),
            job.FinishedAt);
    }

    [Fact]
    public void SecondSuccessIsRejectedAndPreservesOriginalFinishTime()
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);
        var finishedAt = SubmittedAt.AddMinutes(2);

        job.Start(SubmittedAt.AddMinutes(1));
        job.Succeed(finishedAt);

        Assert.Throws<InvalidOperationException>(() =>
            job.Succeed(finishedAt.AddMinutes(1)));

        Assert.Equal(ImportJobStatus.Succeeded, job.Status);
        Assert.Equal(
            (DateTimeOffset?)finishedAt.ToUniversalTime(),
            job.FinishedAt);
    }

    [Fact]
    public void SucceededJobCannotBeStartedAgain()
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);
        var finishedAt = startedAt.AddMinutes(1);

        job.Start(startedAt);
        job.Succeed(finishedAt);

        Assert.Throws<InvalidOperationException>(() =>
            job.Start(finishedAt.AddMinutes(1)));

        Assert.Equal(ImportJobStatus.Succeeded, job.Status);
        Assert.Equal(
            (DateTimeOffset?)startedAt.ToUniversalTime(),
            job.StartedAt);
        Assert.Equal(
            (DateTimeOffset?)finishedAt.ToUniversalTime(),
            job.FinishedAt);
    }
    [Fact]
    public void RunningJobCanFailWithUtcFinishTime()
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);
        var finishedAt = startedAt.AddMinutes(1);

        job.Start(startedAt);
        job.Fail(finishedAt);

        Assert.Equal(ImportJobStatus.Failed, job.Status);
        Assert.True(job.FinishedAt.HasValue);
        Assert.Equal(
            finishedAt.ToUniversalTime(),
            job.FinishedAt.Value);
        Assert.Equal(TimeSpan.Zero, job.FinishedAt.Value.Offset);
        Assert.Equal(
            (DateTimeOffset?)startedAt.ToUniversalTime(),
            job.StartedAt);
    }

    [Fact]
    public void QueuedJobCannotFail()
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);

        Assert.Throws<InvalidOperationException>(() =>
            job.Fail(SubmittedAt.AddMinutes(1)));

        Assert.Equal(ImportJobStatus.Queued, job.Status);
        Assert.Null(job.StartedAt);
        Assert.Null(job.FinishedAt);
    }

    [Fact]
    public void FailureBeforeStartIsRejectedAndJobCanStillFail()
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);

        job.Start(startedAt);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            job.Fail(startedAt.AddTicks(-1)));

        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.Null(job.FinishedAt);
        Assert.Equal(
            (DateTimeOffset?)startedAt.ToUniversalTime(),
            job.StartedAt);

        job.Fail(startedAt);

        Assert.Equal(ImportJobStatus.Failed, job.Status);
        Assert.Equal(
            (DateTimeOffset?)startedAt.ToUniversalTime(),
            job.FinishedAt);
    }

    [Fact]
    public void FailedJobRejectsFurtherTransitionsAndPreservesTimes()
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);
        var finishedAt = startedAt.AddMinutes(1);
        var later = finishedAt.AddMinutes(1);

        job.Start(startedAt);
        job.Fail(finishedAt);

        Assert.Throws<InvalidOperationException>(() => job.Start(later));
        Assert.Throws<InvalidOperationException>(() => job.Succeed(later));
        Assert.Throws<InvalidOperationException>(() => job.Fail(later));

        Assert.Equal(ImportJobStatus.Failed, job.Status);
        Assert.Equal(
            (DateTimeOffset?)startedAt.ToUniversalTime(),
            job.StartedAt);
        Assert.Equal(
            (DateTimeOffset?)finishedAt.ToUniversalTime(),
            job.FinishedAt);
    }

    [Fact]
    public void SucceededJobCannotFailAndPreservesTimes()
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);
        var finishedAt = startedAt.AddMinutes(1);

        job.Start(startedAt);
        job.Succeed(finishedAt);

        Assert.Throws<InvalidOperationException>(() =>
            job.Fail(finishedAt.AddMinutes(1)));

        Assert.Equal(ImportJobStatus.Succeeded, job.Status);
        Assert.Equal(
            (DateTimeOffset?)startedAt.ToUniversalTime(),
            job.StartedAt);
        Assert.Equal(
            (DateTimeOffset?)finishedAt.ToUniversalTime(),
            job.FinishedAt);
    }
}
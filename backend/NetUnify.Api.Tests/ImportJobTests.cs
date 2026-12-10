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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancelStoresUtcFinishTimeAndPreservesStart(bool startFirst)
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);
        var cancelledAt = SubmittedAt.AddMinutes(2);

        if (startFirst)
        {
            job.Start(startedAt);
        }

        job.Cancel(cancelledAt);

        Assert.Equal(ImportJobStatus.Cancelled, job.Status);
        Assert.True(job.FinishedAt.HasValue);
        Assert.Equal(
            cancelledAt.ToUniversalTime(),
            job.FinishedAt.Value);
        Assert.Equal(TimeSpan.Zero, job.FinishedAt.Value.Offset);

        DateTimeOffset? expectedStart =
            startFirst ? startedAt.ToUniversalTime() : null;

        Assert.Equal(expectedStart, job.StartedAt);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancellationBeforeAllowedTimeIsRejected(bool startFirst)
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);

        if (startFirst)
        {
            job.Start(startedAt);
        }

        var earliestFinish = startFirst ? startedAt : SubmittedAt;

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            job.Cancel(earliestFinish.AddTicks(-1)));

        Assert.Equal(
            startFirst ? ImportJobStatus.Running : ImportJobStatus.Queued,
            job.Status);
        Assert.Null(job.FinishedAt);

        DateTimeOffset? expectedStart =
            startFirst ? startedAt.ToUniversalTime() : null;

        Assert.Equal(expectedStart, job.StartedAt);

        job.Cancel(earliestFinish);

        Assert.Equal(ImportJobStatus.Cancelled, job.Status);
        Assert.Equal(
            (DateTimeOffset?)earliestFinish.ToUniversalTime(),
            job.FinishedAt);
        Assert.Equal(expectedStart, job.StartedAt);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancelledJobRejectsFurtherTransitions(bool startFirst)
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);
        var cancelledAt = SubmittedAt.AddMinutes(2);
        var later = cancelledAt.AddMinutes(1);

        if (startFirst)
        {
            job.Start(startedAt);
        }

        job.Cancel(cancelledAt);

        Assert.Throws<InvalidOperationException>(() => job.Start(later));
        Assert.Throws<InvalidOperationException>(() => job.Succeed(later));
        Assert.Throws<InvalidOperationException>(() => job.Fail(later));
        Assert.Throws<InvalidOperationException>(() => job.Cancel(later));

        Assert.Equal(ImportJobStatus.Cancelled, job.Status);
        Assert.Equal(
            (DateTimeOffset?)cancelledAt.ToUniversalTime(),
            job.FinishedAt);

        DateTimeOffset? expectedStart =
            startFirst ? startedAt.ToUniversalTime() : null;

        Assert.Equal(expectedStart, job.StartedAt);
    }

    [Theory]
    [InlineData(ImportJobStatus.Succeeded)]
    [InlineData(ImportJobStatus.Failed)]
    public void CompletedJobCannotBeCancelled(ImportJobStatus finalStatus)
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);
        var finishedAt = startedAt.AddMinutes(1);

        job.Start(startedAt);

        if (finalStatus == ImportJobStatus.Succeeded)
        {
            job.Succeed(finishedAt);
        }
        else
        {
            job.Fail(finishedAt);
        }

        Assert.Throws<InvalidOperationException>(() =>
            job.Cancel(finishedAt.AddMinutes(1)));

        Assert.Equal(finalStatus, job.Status);
        Assert.Equal(
            (DateTimeOffset?)startedAt.ToUniversalTime(),
            job.StartedAt);
        Assert.Equal(
            (DateTimeOffset?)finishedAt.ToUniversalTime(),
            job.FinishedAt);
    }

    [Theory]
    [InlineData(ImportJobStatus.Failed, true)]
    [InlineData(ImportJobStatus.Cancelled, false)]
    [InlineData(ImportJobStatus.Cancelled, true)]
    public void RetryCreatesNewQueuedAttempt(
        ImportJobStatus finalStatus,
        bool startFirst)
    {
        var original = new ImportJob("Liander", "dataset", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);
        var finishedAt = SubmittedAt.AddMinutes(2);
        var retriedAt = SubmittedAt.AddMinutes(3)
            .ToOffset(TimeSpan.FromHours(2));

        if (startFirst)
        {
            original.Start(startedAt);
        }

        if (finalStatus == ImportJobStatus.Failed)
        {
            original.Fail(finishedAt);
        }
        else
        {
            original.Cancel(finishedAt);
        }

        var retry = original.CreateRetry(retriedAt);

        Assert.NotEqual(Guid.Empty, retry.JobId);
        Assert.NotEqual(original.JobId, retry.JobId);
        Assert.Equal((Guid?)original.JobId, retry.RetryOf);
        Assert.Equal(original.Operator, retry.Operator);
        Assert.Equal(original.Dataset, retry.Dataset);
        Assert.Equal(ImportJobStatus.Queued, retry.Status);
        Assert.Equal(retriedAt.ToUniversalTime(), retry.SubmittedAt);
        Assert.Equal(TimeSpan.Zero, retry.SubmittedAt.Offset);
        Assert.Null(retry.StartedAt);
        Assert.Null(retry.FinishedAt);

        Assert.Equal(finalStatus, original.Status);
        Assert.Equal(SubmittedAt.ToUniversalTime(), original.SubmittedAt);
        Assert.Equal(
            (DateTimeOffset?)finishedAt.ToUniversalTime(),
            original.FinishedAt);
        Assert.Null(original.RetryOf);

        DateTimeOffset? expectedStart =
            startFirst ? startedAt.ToUniversalTime() : null;

        Assert.Equal(expectedStart, original.StartedAt);
    }

    [Theory]
    [InlineData(ImportJobStatus.Queued)]
    [InlineData(ImportJobStatus.Running)]
    [InlineData(ImportJobStatus.Succeeded)]
    public void RetryIsRejectedForOtherStatuses(ImportJobStatus status)
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);

        if (status != ImportJobStatus.Queued)
        {
            job.Start(SubmittedAt.AddMinutes(1));
        }

        if (status == ImportJobStatus.Succeeded)
        {
            job.Succeed(SubmittedAt.AddMinutes(2));
        }

        var originalStart = job.StartedAt;
        var originalFinish = job.FinishedAt;

        Assert.Throws<InvalidOperationException>(() =>
            job.CreateRetry(SubmittedAt.AddMinutes(3)));

        Assert.Equal(status, job.Status);
        Assert.Equal(originalStart, job.StartedAt);
        Assert.Equal(originalFinish, job.FinishedAt);
        Assert.Null(job.RetryOf);
    }

    [Theory]
    [InlineData(ImportJobStatus.Failed, true)]
    [InlineData(ImportJobStatus.Cancelled, false)]
    [InlineData(ImportJobStatus.Cancelled, true)]
    public void RetryBeforePreviousFinishIsRejected(
        ImportJobStatus finalStatus,
        bool startFirst)
    {
        var job = new ImportJob("Liander", "dataset", SubmittedAt);
        var startedAt = SubmittedAt.AddMinutes(1);
        var finishedAt = SubmittedAt.AddMinutes(2);

        if (startFirst)
        {
            job.Start(startedAt);
        }

        if (finalStatus == ImportJobStatus.Failed)
        {
            job.Fail(finishedAt);
        }
        else
        {
            job.Cancel(finishedAt);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            job.CreateRetry(finishedAt.AddTicks(-1)));

        Assert.Equal(finalStatus, job.Status);
        Assert.Equal(
            (DateTimeOffset?)finishedAt.ToUniversalTime(),
            job.FinishedAt);
        Assert.Null(job.RetryOf);

        DateTimeOffset? expectedStart =
            startFirst ? startedAt.ToUniversalTime() : null;

        Assert.Equal(expectedStart, job.StartedAt);

        var retry = job.CreateRetry(finishedAt);

        Assert.Equal(ImportJobStatus.Queued, retry.Status);
        Assert.Equal(finishedAt.ToUniversalTime(), retry.SubmittedAt);
        Assert.Equal((Guid?)job.JobId, retry.RetryOf);
    }

    [Fact]
    public void RetryChainReferencesImmediatelyPreviousAttempt()
    {
        var first = new ImportJob("Liander", "dataset", SubmittedAt);
        first.Start(SubmittedAt.AddMinutes(1));
        first.Fail(SubmittedAt.AddMinutes(2));

        var second = first.CreateRetry(SubmittedAt.AddMinutes(3));
        second.Cancel(SubmittedAt.AddMinutes(4));

        var third = second.CreateRetry(SubmittedAt.AddMinutes(5));

        Assert.Null(first.RetryOf);
        Assert.Equal((Guid?)first.JobId, second.RetryOf);
        Assert.Equal((Guid?)second.JobId, third.RetryOf);

        Assert.NotEqual(first.JobId, third.JobId);
        Assert.NotEqual(second.JobId, third.JobId);
        Assert.Equal(ImportJobStatus.Failed, first.Status);
        Assert.Equal(ImportJobStatus.Cancelled, second.Status);
        Assert.Equal(ImportJobStatus.Queued, third.Status);
        Assert.Null(third.StartedAt);
        Assert.Null(third.FinishedAt);
    }
}
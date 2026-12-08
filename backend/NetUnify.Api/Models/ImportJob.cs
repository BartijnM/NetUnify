namespace NetUnify.Api.Models;

public enum ImportJobStatus
{
    Queued,
    Running,
    Succeeded,
    Failed,
    Cancelled
}

public sealed class ImportJob
{
    public Guid JobId { get; } = Guid.NewGuid();
    public string Operator { get; }
    public string Dataset { get; }
    public DateTimeOffset SubmittedAt { get; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }

    public ImportJobStatus Status { get; private set; }
        = ImportJobStatus.Queued;

    public ImportJob(
        string operatorName,
        string dataset,
        DateTimeOffset submittedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operatorName);
        ArgumentException.ThrowIfNullOrWhiteSpace(dataset);

        Operator = operatorName.Trim();
        Dataset = dataset.Trim();
        SubmittedAt = submittedAt.ToUniversalTime();
    }

    public void Start(DateTimeOffset startedAt)
    {
        if (Status != ImportJobStatus.Queued)
        {
            throw new InvalidOperationException(
                "Alleen een wachtende job kan worden gestart.");
        }

        var utcStartedAt = startedAt.ToUniversalTime();

        if (utcStartedAt < SubmittedAt)
        {
            throw new ArgumentOutOfRangeException(
                nameof(startedAt),
                "De starttijd mag niet vóór de aanmaaktijd liggen.");
        }

        StartedAt = utcStartedAt;
        Status = ImportJobStatus.Running;
    }

    public void Succeed(DateTimeOffset finishedAt)
    {
        if (Status != ImportJobStatus.Running || StartedAt is null)
        {
            throw new InvalidOperationException(
                "Alleen een lopende job kan succesvol worden afgerond.");
        }

        var utcFinishedAt = finishedAt.ToUniversalTime();

        if (utcFinishedAt < StartedAt.Value)
        {
            throw new ArgumentOutOfRangeException(
                nameof(finishedAt),
                "De eindtijd mag niet vóór de starttijd liggen.");
        }

        FinishedAt = utcFinishedAt;
        Status = ImportJobStatus.Succeeded;
    }

    public void Fail(DateTimeOffset finishedAt)
    {
        if (Status != ImportJobStatus.Running || StartedAt is null)
        {
            throw new InvalidOperationException(
                "Alleen een lopende job kan als mislukt worden afgesloten.");
        }

        var utcFinishedAt = finishedAt.ToUniversalTime();

        if (utcFinishedAt < StartedAt.Value)
        {
            throw new ArgumentOutOfRangeException(
                nameof(finishedAt),
                "De eindtijd mag niet vóór de starttijd liggen.");
        }

        FinishedAt = utcFinishedAt;
        Status = ImportJobStatus.Failed;
    }
    public void Cancel(DateTimeOffset cancelledAt)
    {
        if (Status != ImportJobStatus.Queued
            && Status != ImportJobStatus.Running)
        {
            throw new InvalidOperationException(
                "Alleen een wachtende of lopende job kan worden geannuleerd.");
        }

        var utcCancelledAt = cancelledAt.ToUniversalTime();
        var earliestFinish = StartedAt ?? SubmittedAt;

        if (utcCancelledAt < earliestFinish)
        {
            throw new ArgumentOutOfRangeException(
                nameof(cancelledAt),
                "De annuleertijd mag niet vóór de aanmaak- of starttijd liggen.");
        }

        FinishedAt = utcCancelledAt;
        Status = ImportJobStatus.Cancelled;
    }
}
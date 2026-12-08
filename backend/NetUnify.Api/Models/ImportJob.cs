namespace NetUnify.Api.Models;

public enum ImportJobStatus
{
    Queued,
    Running
}

public sealed class ImportJob
{
    public Guid JobId { get; } = Guid.NewGuid();
    public string Operator { get; }
    public string Dataset { get; }
    public DateTimeOffset SubmittedAt { get; }
    public DateTimeOffset? StartedAt { get; private set; }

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
}
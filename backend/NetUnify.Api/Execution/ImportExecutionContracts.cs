using NetUnify.Api.Models;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Execution;

public sealed class ImportWorkerOptions
{
    public bool Enabled { get; set; } = true;
    public double AttemptTimeoutSeconds { get; set; } = 120;
    public double SourceHttpTimeoutSeconds { get; set; } = 30;
    public double HeartbeatSeconds { get; set; } = 20;
    public double CancellationPollSeconds { get; set; } = 1;
    public double RecoverySeconds { get; set; } = 30;
    public string? StedinShapefilePath { get; set; }

    public void Validate(JobStorageOptions storage)
    {
        if (!InRange(AttemptTimeoutSeconds, .05, 600)
            || !InRange(SourceHttpTimeoutSeconds, .05, 120)
            || !InRange(HeartbeatSeconds, .02, 30)
            || !InRange(CancellationPollSeconds, .01, 5)
            || !InRange(RecoverySeconds, .05, 300)
            || CancellationPollSeconds > HeartbeatSeconds
            || HeartbeatSeconds >= storage.LeaseSeconds / 2d)
            throw new InvalidOperationException("Worker timing limits are invalid.");
    }

    private static bool InRange(double value, double min, double max) =>
        double.IsFinite(value) && value >= min && value <= max;
}

public sealed record ImportExecutionResult(ImportResult Result, SnapshotMetadata Metadata);

public interface IImportSourceExecutor
{
    Task<ImportExecutionResult> ExecuteAsync(StoredImportJob job,
        CancellationToken cancellationToken = default);
}

public sealed class ImportExecutionException : Exception
{
    public string Code { get; }
    public ImportExecutionException(string code) : base("The source import could not be completed.")
    {
        Code = code;
    }
}

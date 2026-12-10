using System.Threading.Channels;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Execution;

// One coalescing wake-up, never a queue of jobs or per-request delegates.
public sealed class ImportWorkerSignal
{
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    {
        SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.DropWrite
    });

    public void Wake() => _channel.Writer.TryWrite(true);

    public async Task WaitAsync(TimeSpan recoveryInterval, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var signal = _channel.Reader.ReadAsync(wait.Token).AsTask();
        var recovery = Task.Delay(recoveryInterval, clock, wait.Token);
        try { await await Task.WhenAny(signal, recovery); }
        finally
        {
            await wait.CancelAsync();
            try { await signal; } catch (OperationCanceledException) { }
            try { await recovery; } catch (OperationCanceledException) { }
        }
        cancellationToken.ThrowIfCancellationRequested();
    }
}

public sealed class DurableJobService(
    IDurableImportJobRepository repository, ImportWorkerSignal signal, TimeProvider clock)
{
    public async Task<JobSubmissionResult> SubmitAsync(JobSubmission submission,
        CancellationToken cancellationToken = default)
    {
        var result = await repository.SubmitAsync(submission, clock.GetUtcNow(), cancellationToken);
        signal.Wake(); // Database acceptance comes first. The periodic sweep covers a lost wake-up.
        return result;
    }

    public async Task<JobSubmissionResult> RetryAsync(Guid previousId, string actorId,
        string key, string? traceId = null, CancellationToken cancellationToken = default)
    {
        var result = await repository.RetryAsync(previousId, actorId, key,
            clock.GetUtcNow(), traceId, cancellationToken);
        signal.Wake();
        return result;
    }

    public async Task<StoredImportJob?> CancelAsync(Guid jobId, string actorId,
        string? traceId = null, CancellationToken cancellationToken = default)
    {
        var result = await repository.RequestCancellationAsync(jobId, actorId,
            clock.GetUtcNow(), traceId, cancellationToken);
        signal.Wake();
        return result;
    }

    public Task<StoredImportJob?> GetAsync(Guid jobId, CancellationToken cancellationToken = default) =>
        repository.GetJobAsync(jobId, cancellationToken);
}

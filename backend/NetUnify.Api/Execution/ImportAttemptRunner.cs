using NetUnify.Api.Models;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Execution;

public sealed class ImportAttemptRunner(
    IDurableImportJobRepository repository, IImportSourceExecutor executor,
    ImportWorkerOptions options, TimeProvider clock, ILogger<ImportAttemptRunner> logger)
{
    public async Task RunAsync(JobClaim claim, CancellationToken stoppingToken)
    {
        using var timeout = new CancellationTokenSource(
            TimeSpan.FromSeconds(options.AttemptTimeoutSeconds), clock);
        using var cancelled = new CancellationTokenSource();
        using var lost = new CancellationTokenSource();
        using var execution = CancellationTokenSource.CreateLinkedTokenSource(
            stoppingToken, timeout.Token, cancelled.Token, lost.Token);
        using var monitoring = new CancellationTokenSource();
        var monitor = MonitorAsync(claim, cancelled, lost, monitoring.Token);
        string? failure = null;
        try
        {
            if (!await repository.HeartbeatAsync(claim, clock.GetUtcNow(), execution.Token)) return;
            var current = await repository.GetJobAsync(claim.Job.JobId, execution.Token);
            if (current?.CancelRequested == true) await cancelled.CancelAsync();
            execution.Token.ThrowIfCancellationRequested();
            // The mapping and shapefile reader have synchronous sections; keep monitoring independently schedulable.
            var output = await Task.Run(() => executor.ExecuteAsync(claim.Job, execution.Token),
                CancellationToken.None);
            await StopMonitoringAsync(monitoring, monitor);
            execution.Token.ThrowIfCancellationRequested();
            if (!await repository.UpdateProgressAsync(claim, output.Result.Read,
                output.Result.Assets.Count, output.Result.Quarantine.Count, clock.GetUtcNow(), execution.Token))
                return;
            execution.Token.ThrowIfCancellationRequested();
            var outcome = await repository.CompleteAsync(claim, output.Result, output.Metadata,
                clock.GetUtcNow(), execution.Token);
            logger.LogInformation("Import {JobId} finished with {Outcome}.", claim.Job.JobId, outcome);
            return;
        }
        catch (OperationCanceledException)
        {
            failure = timeout.IsCancellationRequested ? "JOB_TIMEOUT"
                : stoppingToken.IsCancellationRequested ? "WORKER_INTERRUPTED" : "IMPORT_FAILED";
        }
        catch (ImportExecutionException ex) { failure = SafeCode(ex.Code); }
        catch (Exception) { failure = "IMPORT_FAILED"; }
        finally
        {
            await StopMonitoringAsync(monitoring, monitor);
        }

        // Source execution has stopped before releasing the slot. Never abandon an unobserved task.
        if (lost.IsCancellationRequested) return;
        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10), clock);
        var job = await repository.GetJobAsync(claim.Job.JobId, cleanup.Token);
        if (job?.CancelRequested == true)
            await repository.AcknowledgeCancellationAsync(claim, clock.GetUtcNow(), cleanup.Token);
        else
            await repository.FailAsync(claim, failure ?? "IMPORT_FAILED", clock.GetUtcNow(), cleanup.Token);
        logger.LogInformation("Import {JobId} stopped with {Code}.", claim.Job.JobId,
            job?.CancelRequested == true ? "CANCELLED" : failure);
    }

    private async Task MonitorAsync(JobClaim claim, CancellationTokenSource cancelled,
        CancellationTokenSource lost, CancellationToken stoppingToken)
    {
        try
        {
            var heartbeatAt = clock.GetTimestamp();
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.CancellationPollSeconds), clock);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var job = await repository.GetJobAsync(claim.Job.JobId, stoppingToken);
                if (job?.Status != ImportJobStatus.Running)
                {
                    await lost.CancelAsync();
                    return;
                }
                if (job.CancelRequested)
                {
                    await cancelled.CancelAsync();
                    return;
                }
                if (clock.GetElapsedTime(heartbeatAt).TotalSeconds >= options.HeartbeatSeconds)
                {
                    if (!await repository.HeartbeatAsync(claim, clock.GetUtcNow(), stoppingToken))
                    {
                        await lost.CancelAsync();
                        return;
                    }
                    heartbeatAt = clock.GetTimestamp();
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception)
        {
            // Fail closed on monitoring/storage failure. Recovery owns an uncertain lease.
            await lost.CancelAsync();
            logger.LogWarning("Import {JobId} lost its monitoring connection.", claim.Job.JobId);
        }
    }

    private static async Task StopMonitoringAsync(CancellationTokenSource monitoring, Task monitor)
    {
        await monitoring.CancelAsync();
        await monitor;
    }

    private static string SafeCode(string code) => code is
        "SOURCE_HTTP_ERROR" or "SOURCE_INVALID_RESPONSE" or "SOURCE_FILES_MISSING"
        or "SOURCE_UNAVAILABLE" or "MAPPING_VERSION_UNSUPPORTED" or "SELECTION_TOO_LARGE" ? code : "IMPORT_FAILED";
}

using Microsoft.EntityFrameworkCore;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Execution;

public sealed class ImportWorker(
    IServiceScopeFactory scopes, ImportWorkerSignal signal, ImportWorkerOptions options,
    TimeProvider clock, ILogger<ImportWorker> logger) : BackgroundService
{
    private readonly string _workerId = "worker:" + Guid.NewGuid().ToString("N");

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<JobDbContextFactory>();
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        if ((await db.Database.GetPendingMigrationsAsync(cancellationToken)).Any())
            throw new InvalidOperationException(
                "Apply storage migrations with --storage-action=migrate before starting the worker.");
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var repository = scope.ServiceProvider.GetRequiredService<IDurableImportJobRepository>();
                await repository.RecoverExpiredAsync(clock.GetUtcNow(), stoppingToken);
                var claim = await repository.TryClaimNextAsync(_workerId, clock.GetUtcNow(), stoppingToken);
                if (claim is not null)
                {
                    await scope.ServiceProvider.GetRequiredService<ImportAttemptRunner>()
                        .RunAsync(claim, stoppingToken);
                    continue;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception)
            {
                // No raw exception/path/source data in application logs; do not retry an import automatically.
                logger.LogWarning("Worker cycle interrupted; durable recovery will retry coordination.");
            }
            try
            {
                await signal.WaitAsync(TimeSpan.FromSeconds(options.RecoverySeconds), clock, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}

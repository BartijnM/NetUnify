using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NetUnify.Api.Execution;
using NetUnify.Api.Models;
using NetUnify.Api.Persistence;
using NetUnify.Api.Tests.Persistence;

namespace NetUnify.Api.Tests.Execution;

public sealed class DelegateSource(
    Func<StoredImportJob, CancellationToken, Task<ImportExecutionResult>> action) : IImportSourceExecutor
{
    private int _calls;
    public int Calls => Volatile.Read(ref _calls);
    public Task<ImportExecutionResult> ExecuteAsync(StoredImportJob job, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        return action(job, cancellationToken);
    }
}

public static class WorkerFixture
{
    public static ImportWorkerOptions Options(double timeout = 3) => new()
    {
        AttemptTimeoutSeconds = timeout, SourceHttpTimeoutSeconds = 1,
        HeartbeatSeconds = .08, CancellationPollSeconds = .02, RecoverySeconds = .1
    };

    public static ImportExecutionResult Output(StoredImportJob job, TimeProvider clock, bool empty = false)
    {
        var claim = new JobClaim(job, Guid.NewGuid(), "fixture", clock.GetUtcNow().AddSeconds(90));
        return new(empty
            ? new ImportResult(job.JobId, job.MappingVersion, 0, Array.Empty<Asset>(), Array.Empty<QuarantineRecord>())
            : PersistenceFixture.Result(claim),
            new SnapshotMetadata(PersistenceFixture.Dataset(claim), clock.GetUtcNow()));
    }

    public static ImportAttemptRunner Runner(PersistenceFixture fixture, IImportSourceExecutor source,
        ImportWorkerOptions? options = null) =>
        new(fixture.Repository, source, options ?? Options(), fixture.Clock,
            NullLogger<ImportAttemptRunner>.Instance);

    public static TaskCompletionSource Started() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static async Task UntilAsync(Func<Task<bool>> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!await condition()) await Task.Delay(10, timeout.Token);
    }

    public static IHost Host(PersistenceFixture fixture, IImportSourceExecutor source,
        ImportWorkerOptions? options = null) =>
        new HostBuilder().ConfigureServices(services =>
        {
            services.AddLogging(builder => builder.ClearProviders());
            services.AddSingleton(fixture.Factory);
            services.AddSingleton(fixture.Options);
            services.AddSingleton<TimeProvider>(fixture.Clock);
            services.AddSingleton(options ?? Options());
            services.AddSingleton(source);
            services.AddSingleton<ImportWorkerSignal>();
            services.AddScoped<IDurableImportJobRepository>(_ => fixture.Repository);
            services.AddScoped<ImportAttemptRunner>();
            services.AddScoped<DurableJobService>();
            services.AddHostedService<ImportWorker>();
        }).UseDefaultServiceProvider(options => options.ValidateScopes = true).Build();
}

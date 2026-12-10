using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetUnify.Api.Execution;
using NetUnify.Api.Models;
using NetUnify.Api.Persistence;
using NetUnify.Api.Tests.Persistence;

namespace NetUnify.Api.Tests.Execution;

public sealed class ImportWorkerTests
{
    [Theory]
    [InlineData("liander-lv-sample", false)]
    [InlineData("enexis-mv-sample", false)]
    [InlineData("stedin-mv-sample", false)]
    [InlineData("liander-lv-sample", true)]
    public async Task RunnerCommitsResultAndPublication(string profile, bool empty)
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        var claim = await fixture.ClaimAsync(profile);
        var source = new DelegateSource((job, _) => Task.FromResult(WorkerFixture.Output(job, fixture.Clock, empty)));
        await WorkerFixture.Runner(fixture, source).RunAsync(claim, CancellationToken.None);
        var job = (await fixture.Repository.GetJobAsync(claim.Job.JobId))!;
        Assert.Equal(ImportJobStatus.Succeeded, job.Status);
        Assert.True(job.CountsAreFinal);
        Assert.Equal(empty ? 0 : 2, job.Read);
        Assert.Equal(job.JobId, Assert.Single(await fixture.Repository.GetPublishedSnapshotsAsync()).JobId);
        Assert.Equal(empty ? 0 : 1, (await fixture.Repository.GetResultAsync(job.JobId))!.Assets.Count);
    }

    [Theory]
    [InlineData("SOURCE_HTTP_ERROR")]
    [InlineData("SOURCE_INVALID_RESPONSE")]
    [InlineData("SOURCE_FILES_MISSING")]
    [InlineData("SOURCE_UNAVAILABLE")]
    [InlineData("MAPPING_VERSION_UNSUPPORTED")]
    [InlineData("secret-path:C:/private", "IMPORT_FAILED")]
    public async Task FailureIsSafeAndPreservesPreviousPublication(string code, string? expected = null)
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        var first = await fixture.ClaimAsync();
        await fixture.Repository.CompleteAsync(first, PersistenceFixture.Result(first),
            PersistenceFixture.Metadata(first), PersistenceFixture.FinishAt(first));
        fixture.Clock.Set(PersistenceFixture.FinishAt(first));
        var next = await fixture.ClaimAsync(at: fixture.Clock.GetUtcNow());
        var source = new DelegateSource((_, _) => throw new ImportExecutionException(code));
        await WorkerFixture.Runner(fixture, source).RunAsync(next, CancellationToken.None);
        var job = (await fixture.Repository.GetJobAsync(next.Job.JobId))!;
        Assert.Equal(ImportJobStatus.Failed, job.Status);
        Assert.Equal(expected ?? code, job.ErrorCode);
        Assert.Equal(first.Job.JobId, Assert.Single(await fixture.Repository.GetPublishedSnapshotsAsync()).JobId);
        Assert.Null(await fixture.Repository.GetResultAsync(job.JobId));
    }

    [Fact]
    public async Task UnexpectedExceptionIsNotStoredAsExceptionText()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        var claim = await fixture.ClaimAsync();
        var source = new DelegateSource((_, _) => throw new Exception("password=do-not-log"));
        await WorkerFixture.Runner(fixture, source).RunAsync(claim, CancellationToken.None);
        Assert.Equal("IMPORT_FAILED", (await fixture.Repository.GetJobAsync(claim.Job.JobId))!.ErrorCode);
        Assert.DoesNotContain(await fixture.Repository.GetAuditAsync(claim.Job.JobId),
            e => e.ErrorCode?.Contains("password", StringComparison.Ordinal) == true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationWaitsForExecutionToStopBeforeReleasingSlot(bool ignoreTokenUntilReleased)
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        var claim = await fixture.ClaimAsync();
        var started = WorkerFixture.Started();
        var release = WorkerFixture.Started();
        var stopped = WorkerFixture.Started();
        var source = new DelegateSource(async (job, token) =>
        {
            started.SetResult();
            try
            {
                if (ignoreTokenUntilReleased) await release.Task;
                else await Task.Delay(Timeout.Infinite, token);
                return WorkerFixture.Output(job, fixture.Clock);
            }
            finally { stopped.SetResult(); }
        });
        var running = WorkerFixture.Runner(fixture, source).RunAsync(claim, CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await fixture.Repository.RequestCancellationAsync(claim.Job.JobId, fixture.Actor, fixture.Clock.GetUtcNow());
        if (ignoreTokenUntilReleased)
        {
            await Task.Delay(70);
            Assert.Equal(ImportJobStatus.Running, (await fixture.Repository.GetJobAsync(claim.Job.JobId))!.Status);
            Assert.False(stopped.Task.IsCompleted);
            Assert.False(running.IsCompleted);
            release.SetResult();
        }
        await running.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(stopped.Task.IsCompleted);
        Assert.Equal(ImportJobStatus.Cancelled, (await fixture.Repository.GetJobAsync(claim.Job.JobId))!.Status);
        Assert.Empty(await fixture.Repository.GetPublishedSnapshotsAsync());
    }

    [Fact]
    public async Task CancellationAlreadyRequestedSkipsSource()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        var claim = await fixture.ClaimAsync();
        await fixture.Repository.RequestCancellationAsync(claim.Job.JobId, fixture.Actor, fixture.Clock.GetUtcNow());
        var source = new DelegateSource((job, _) => Task.FromResult(WorkerFixture.Output(job, fixture.Clock)));
        await WorkerFixture.Runner(fixture, source).RunAsync(claim, CancellationToken.None);
        Assert.Equal(0, source.Calls);
        Assert.Equal(ImportJobStatus.Cancelled, (await fixture.Repository.GetJobAsync(claim.Job.JobId))!.Status);
    }

    [Fact]
    public async Task AttemptTimeoutFailsAndDoesNotPublish()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        var claim = await fixture.ClaimAsync();
        var source = new DelegateSource(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException();
        });
        await WorkerFixture.Runner(fixture, source, WorkerFixture.Options(.15))
            .RunAsync(claim, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        var job = (await fixture.Repository.GetJobAsync(claim.Job.JobId))!;
        Assert.Equal(ImportJobStatus.Failed, job.Status);
        Assert.Equal("JOB_TIMEOUT", job.ErrorCode);
        Assert.Empty(await fixture.Repository.GetPublishedSnapshotsAsync());
    }

    [Fact]
    public async Task HostStopFailsOnlyAfterSourceStops()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        var claim = await fixture.ClaimAsync();
        using var stopping = new CancellationTokenSource();
        var started = WorkerFixture.Started();
        var source = new DelegateSource(async (_, token) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException();
        });
        var task = WorkerFixture.Runner(fixture, source).RunAsync(claim, stopping.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await stopping.CancelAsync();
        await task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("WORKER_INTERRUPTED", (await fixture.Repository.GetJobAsync(claim.Job.JobId))!.ErrorCode);
    }

    [Fact]
    public async Task ExpiredLeaseCannotPublishOrExecuteAgain()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        var claim = await fixture.ClaimAsync();
        var source = new DelegateSource((job, _) =>
        {
            fixture.Clock.Set(claim.LeaseUntil.AddSeconds(1));
            return Task.FromResult(WorkerFixture.Output(job, fixture.Clock));
        });
        await WorkerFixture.Runner(fixture, source).RunAsync(claim, CancellationToken.None);
        Assert.Empty(await fixture.Repository.GetPublishedSnapshotsAsync());
        Assert.Equal(1, await fixture.Repository.RecoverExpiredAsync(fixture.Clock.GetUtcNow()));
        await WorkerFixture.Runner(fixture, source).RunAsync(claim, CancellationToken.None);
        Assert.Equal(1, source.Calls);
        Assert.Equal("WORKER_INTERRUPTED", (await fixture.Repository.GetJobAsync(claim.Job.JobId))!.ErrorCode);
    }

    [Fact]
    public async Task MonitorCancelsExecutionWhenLeaseIsTakenAway()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        var claim = await fixture.ClaimAsync();
        var started = WorkerFixture.Started();
        var source = new DelegateSource(async (_, token) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException();
        });
        var task = WorkerFixture.Runner(fixture, source).RunAsync(claim, CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        fixture.Clock.Set(claim.LeaseUntil.AddSeconds(1));
        await fixture.Repository.RecoverExpiredAsync(fixture.Clock.GetUtcNow());
        await task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("WORKER_INTERRUPTED", (await fixture.Repository.GetJobAsync(claim.Job.JobId))!.ErrorCode);
        Assert.Empty(await fixture.Repository.GetPublishedSnapshotsAsync());
    }

    [Fact]
    public async Task HeartbeatKeepsTheClaimAliveDuringExecution()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        var claim = await fixture.ClaimAsync();
        var started = WorkerFixture.Started();
        var release = WorkerFixture.Started();
        var source = new DelegateSource(async (job, _) =>
        {
            started.SetResult();
            await release.Task;
            return WorkerFixture.Output(job, fixture.Clock);
        });
        var task = WorkerFixture.Runner(fixture, source).RunAsync(claim, CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        fixture.Clock.Set(claim.LeaseUntil.AddSeconds(-1));
        await WorkerFixture.UntilAsync(async () =>
        {
            await using var db = fixture.Factory.CreateDbContext();
            return (await db.WorkerSlots.SingleAsync()).LeaseUntilUtcTicks > claim.LeaseUntil.UtcTicks;
        });
        fixture.Clock.Set(claim.LeaseUntil.AddSeconds(1));
        Assert.Equal(0, await fixture.Repository.RecoverExpiredAsync(fixture.Clock.GetUtcNow()));
        release.SetResult();
        await task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(ImportJobStatus.Succeeded, (await fixture.Repository.GetJobAsync(claim.Job.JobId))!.Status);
    }

    [Fact]
    public async Task InvalidResultFailsWithoutPartialPublication()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        var claim = await fixture.ClaimAsync();
        var source = new DelegateSource((job, _) =>
        {
            var output = WorkerFixture.Output(job, fixture.Clock);
            return Task.FromResult(output with { Result = output.Result with { Read = 50 } });
        });
        await WorkerFixture.Runner(fixture, source).RunAsync(claim, CancellationToken.None);
        Assert.Equal("IMPORT_FAILED", (await fixture.Repository.GetJobAsync(claim.Job.JobId))!.ErrorCode);
        Assert.Empty(await fixture.Repository.GetPublishedSnapshotsAsync());
    }

    [Fact]
    public async Task StartupDrainsQueuedJobsWithoutSignalAndNewHostReadsThem()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        var one = await fixture.SubmitAsync();
        var two = await fixture.SubmitAsync(profile: "enexis-mv-sample");
        var source = new DelegateSource((job, _) => Task.FromResult(WorkerFixture.Output(job, fixture.Clock)));
        using (var host = WorkerFixture.Host(fixture, source))
        {
            await host.StartAsync();
            await WorkerFixture.UntilAsync(async () =>
                (await fixture.Repository.GetJobAsync(one.Job.JobId))!.Status == ImportJobStatus.Succeeded
                && (await fixture.Repository.GetJobAsync(two.Job.JobId))!.Status == ImportJobStatus.Succeeded);
            await host.StopAsync();
        }
        using (var host = WorkerFixture.Host(fixture, source))
        {
            await host.StartAsync();
            using var scope = host.Services.CreateScope();
            Assert.Equal(2, (await scope.ServiceProvider.GetRequiredService<IDurableImportJobRepository>()
                .GetPublishedSnapshotsAsync()).Count);
            await host.StopAsync();
        }
        Assert.Equal(2, source.Calls);
    }

    [Fact]
    public async Task RecoverySweepFindsCommittedJobWithoutWakeup()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        var source = new DelegateSource((job, _) => Task.FromResult(WorkerFixture.Output(job, fixture.Clock)));
        using var host = WorkerFixture.Host(fixture, source);
        await host.StartAsync();
        var job = await fixture.SubmitAsync(); // Bypass service/signal deliberately.
        await WorkerFixture.UntilAsync(async () =>
            (await fixture.Repository.GetJobAsync(job.Job.JobId))!.Status == ImportJobStatus.Succeeded);
        await host.StopAsync();
    }

    [Fact]
    public async Task TwoHostsCannotExecuteSameJobAndQueuedCancelIsNotExecuted()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        var job = await fixture.SubmitAsync();
        var cancelled = await fixture.SubmitAsync();
        await fixture.Repository.RequestCancellationAsync(cancelled.Job.JobId, fixture.Actor, fixture.Clock.GetUtcNow());
        var started = WorkerFixture.Started();
        var release = WorkerFixture.Started();
        var source = new DelegateSource(async (current, _) =>
        {
            started.TrySetResult();
            await release.Task;
            return WorkerFixture.Output(current, fixture.Clock);
        });
        using var first = WorkerFixture.Host(fixture, source);
        using var second = WorkerFixture.Host(fixture, source);
        await Task.WhenAll(first.StartAsync(), second.StartAsync());
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, source.Calls);
        release.SetResult();
        await WorkerFixture.UntilAsync(async () =>
            (await fixture.Repository.GetJobAsync(job.Job.JobId))!.Status == ImportJobStatus.Succeeded);
        await Task.WhenAll(first.StopAsync(), second.StopAsync());
        Assert.Equal(1, source.Calls);
        Assert.Equal(ImportJobStatus.Cancelled, (await fixture.Repository.GetJobAsync(cancelled.Job.JobId))!.Status);
    }

    [Fact]
    public async Task StartupRecoversExpiredOwnerAndRetryMakesNewAttempt()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        var abandoned = await fixture.ClaimAsync();
        fixture.Clock.Set(abandoned.LeaseUntil.AddSeconds(1));
        var source = new DelegateSource((job, _) => Task.FromResult(WorkerFixture.Output(job, fixture.Clock)));
        using var host = WorkerFixture.Host(fixture, source);
        await host.StartAsync();
        await WorkerFixture.UntilAsync(async () =>
            (await fixture.Repository.GetJobAsync(abandoned.Job.JobId))!.Status == ImportJobStatus.Failed);
        using var scope = host.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<DurableJobService>();
        var retry = await service.RetryAsync(abandoned.Job.JobId, fixture.Actor, "retry-key");
        var repeat = await service.RetryAsync(abandoned.Job.JobId, fixture.Actor, "retry-key");
        Assert.Equal(retry.Job.JobId, repeat.Job.JobId);
        Assert.NotEqual(abandoned.Job.JobId, retry.Job.JobId);
        Assert.Equal(abandoned.Job.JobId, retry.Job.RetryOf);
        await WorkerFixture.UntilAsync(async () =>
            (await fixture.Repository.GetJobAsync(retry.Job.JobId))!.Status == ImportJobStatus.Succeeded);
        await host.StopAsync();
        Assert.Equal(1, source.Calls);
        Assert.Equal(ImportJobStatus.Failed, (await fixture.Repository.GetJobAsync(abandoned.Job.JobId))!.Status);
    }

    [Fact]
    public async Task ServiceAcceptsBeforeWakeAndIdempotentRepeatDoesNotReexecute()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        var source = new DelegateSource((job, _) => Task.FromResult(WorkerFixture.Output(job, fixture.Clock)));
        using var host = WorkerFixture.Host(fixture, source);
        await host.StartAsync();
        using var scope = host.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<DurableJobService>();
        var input = new JobSubmission("liander-lv-sample", fixture.Actor, "one-request");
        var first = await service.SubmitAsync(input);
        var repeat = await service.SubmitAsync(input);
        Assert.Equal(first.Job.JobId, repeat.Job.JobId);
        await WorkerFixture.UntilAsync(async () => (await service.GetAsync(first.Job.JobId))!.Status == ImportJobStatus.Succeeded);
        Assert.Null(await service.GetAsync(Guid.NewGuid()));
        await host.StopAsync();
        Assert.Equal(1, source.Calls);
    }

    [Fact]
    public async Task SignalCoalescesAndWaitCancellationLeavesNoPendingReader()
    {
        var signal = new ImportWorkerSignal();
        for (var i = 0; i < 1000; i++) signal.Wake();
        await signal.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, CancellationToken.None);
        using var cancelled = new CancellationTokenSource();
        var waiting = signal.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, cancelled.Token);
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        signal.Wake();
        await signal.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, CancellationToken.None);
    }

    [Fact]
    public async Task MissingMigrationPreventsWorkerStart()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        await using (var db = fixture.Factory.CreateDbContext())
            await db.Database.EnsureDeletedAsync();
        var source = new DelegateSource((job, _) => Task.FromResult(WorkerFixture.Output(job, fixture.Clock)));
        using var host = WorkerFixture.Host(fixture, source);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => host.StartAsync());
        Assert.Contains("storage-action=migrate", error.Message);
        Assert.Equal(0, source.Calls);
    }
    [Fact]
    public async Task SeparateApiProcessRecoversExpiredClaimAndServesDurableJob()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        fixture.Clock.Set(DateTimeOffset.UtcNow.AddMinutes(-5));
        var job = await fixture.SubmitAsync(at: fixture.Clock.GetUtcNow());
        var claim = await fixture.Repository.TryClaimAsync(job.Job.JobId, "dead-process", fixture.Clock.GetUtcNow());
        Assert.NotNull(claim);
        await using var api = await ApiProcess.StartAsync(fixture, "Development", worker: true);
        await WorkerFixture.UntilAsync(async () =>
            (await fixture.Repository.GetJobAsync(job.Job.JobId))!.Status == ImportJobStatus.Failed);
        var response = await api.Client.GetFromJsonAsync<JsonElement>("/dev/jobs/" + job.Job.JobId);
        Assert.Equal("failed", response.GetProperty("status").GetString());
        Assert.Equal("WORKER_INTERRUPTED", response.GetProperty("errorCode").GetString());
        Assert.Empty(await fixture.Repository.GetPublishedSnapshotsAsync());
    }

    [Fact]
    public async Task DevelopmentHttpCreatesPersistentJobAndProductionHidesRoutes()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        Guid id;
        await using (var api = await ApiProcess.StartAsync(fixture, "Development", worker: false))
        {
            using var post = await api.Client.PostAsync("/dev/jobs/sample", null);
            Assert.Equal(HttpStatusCode.Created, post.StatusCode);
            var created = await post.Content.ReadFromJsonAsync<JsonElement>();
            id = created.GetProperty("jobId").GetGuid();
            Assert.Equal("/dev/jobs/" + id, post.Headers.Location!.OriginalString);
            Assert.Equal("queued", created.GetProperty("status").GetString());
            Assert.NotNull(await fixture.Repository.GetJobAsync(id));
            using var missing = await api.Client.GetAsync("/dev/jobs/" + Guid.Empty);
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }
        await using (var api = await ApiProcess.StartAsync(fixture, "Development", worker: false))
        {
            var stored = await api.Client.GetFromJsonAsync<JsonElement>("/dev/jobs/" + id);
            Assert.Equal(id, stored.GetProperty("jobId").GetGuid());
            Assert.Equal("queued", stored.GetProperty("status").GetString());
        }
        await using (var api = await ApiProcess.StartAsync(fixture, "Production", worker: false))
        {
            using var post = await api.Client.PostAsync("/dev/jobs/sample", null);
            using var get = await api.Client.GetAsync("/dev/jobs/" + id);
            Assert.Equal(HttpStatusCode.NotFound, post.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        }
    }

    private sealed class ApiProcess : IAsyncDisposable
    {
        private readonly Process _process;
        private readonly Task<string> _output;
        private readonly Task<string> _errors;
        public HttpClient Client { get; }

        private ApiProcess(ProcessStartInfo info, string url)
        {
            _process = Process.Start(info)!;
            _output = _process.StandardOutput.ReadToEndAsync();
            _errors = _process.StandardError.ReadToEndAsync();
            Client = new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromSeconds(10) };
        }

        public static async Task<ApiProcess> StartAsync(PersistenceFixture fixture, string environment, bool worker)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var info = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
                CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = AppContext.BaseDirectory
            };
            info.ArgumentList.Add(typeof(ImportWorker).Assembly.Location);
            info.ArgumentList.Add("--urls=" + url);
            info.Environment["ASPNETCORE_ENVIRONMENT"] = environment;
            info.Environment["DOTNET_ENVIRONMENT"] = environment;
            info.Environment["Storage__Provider"] = "Sqlite";
            info.Environment["Storage__ConnectionString"] = fixture.Options.ConnectionString;
            info.Environment["Worker__Enabled"] = worker.ToString();
            info.Environment["Worker__RecoverySeconds"] = "0.1";
            var api = new ApiProcess(info, url);
            try
            {
                var timer = Stopwatch.StartNew();
                while (timer.Elapsed < TimeSpan.FromSeconds(15))
                {
                    if (api._process.HasExited)
                        throw new InvalidOperationException(await api._output + await api._errors);
                    try
                    {
                        using var response = await api.Client.GetAsync("/health/live");
                        if (response.IsSuccessStatusCode) return api;
                    }
                    catch (HttpRequestException) { }
                    catch (TaskCanceledException) { }
                    await Task.Delay(50);
                }
                throw new TimeoutException("Test API did not start.");
            }
            catch { await api.DisposeAsync(); throw; }
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            if (!_process.HasExited) _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync();
            await Task.WhenAll(_output, _errors);
            _process.Dispose();
        }
    }

}

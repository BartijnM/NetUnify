using System.Net;
using System.Text;
using NetUnify.Api.Connectors;
using NetUnify.Api.Models;
using NetUnify.Api.Services;

namespace NetUnify.Api.Tests;

public sealed class LianderJobExecutorTests
{
    private static readonly DateTimeOffset SubmittedAt =
        new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private const string EmptyJson = """
        {
          "spatialReference": { "wkid": 28992 },
          "features": []
        }
        """;

    private const string MixedJson = """
        {
          "spatialReference": { "wkid": 28992 },
          "features": [
            {
              "attributes": { "OBJECTID": 1 },
              "geometry": {
                "paths": [
                  [[210650, 467800], [210660, 467810]]
                ]
              }
            },
            {
              "attributes": { "OBJECTID": 2 },
              "geometry": { "paths": [] }
            }
          ]
        }
        """;

    [Fact]
    public void NullConnectorIsRejected()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new LianderJobExecutor(null!));
    }

    [Fact]
    public async Task NullJobIsRejectedBeforeSourceRequest()
    {
        var handler = FixedHandler();
        using var client = new HttpClient(handler);
        var executor = new LianderJobExecutor(new LianderConnector(client));

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            executor.ExecuteAsync(null!));

        Assert.Equal(0, handler.Calls);
    }

    [Theory]
    [InlineData("Enexis", "Liander_Open_Data_Elektra/112")]
    [InlineData("Liander", "other-dataset")]
    public async Task UnsupportedSourceIsRejectedBeforeSourceRequest(
        string operatorName,
        string dataset)
    {
        var handler = FixedHandler();
        using var client = new HttpClient(handler);
        var executor = new LianderJobExecutor(new LianderConnector(client));
        var job = NewJob(operatorName: operatorName, dataset: dataset);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            executor.ExecuteAsync(job));

        Assert.Equal(0, handler.Calls);
        Assert.Equal(ImportJobStatus.Running, job.Status);
    }

    [Theory]
    [InlineData(ImportJobStatus.Queued)]
    [InlineData(ImportJobStatus.Succeeded)]
    [InlineData(ImportJobStatus.Failed)]
    [InlineData(ImportJobStatus.Cancelled)]
    public async Task NonRunningJobIsRejectedBeforeSourceRequest(
        ImportJobStatus status)
    {
        var handler = FixedHandler();
        using var client = new HttpClient(handler);
        var executor = new LianderJobExecutor(new LianderConnector(client));
        var job = NewJob(status);
        var originalStart = job.StartedAt;
        var originalFinish = job.FinishedAt;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            executor.ExecuteAsync(job));

        Assert.Equal(0, handler.Calls);
        Assert.Equal(status, job.Status);
        Assert.Equal(originalStart, job.StartedAt);
        Assert.Equal(originalFinish, job.FinishedAt);
    }

    [Fact]
    public async Task ResultAndRecordsUseTheExecutingJobId()
    {
        var handler = FixedHandler(MixedJson);
        using var client = new HttpClient(handler);
        var executor = new LianderJobExecutor(new LianderConnector(client));
        var job = NewJob();

        var result = await executor.ExecuteAsync(job);

        Assert.Equal(1, handler.Calls);
        Assert.Equal(job.JobId, result.JobId);
        Assert.Equal("liander-lv-v1", result.MappingVersion);
        Assert.Equal(2, result.Read);

        var asset = Assert.Single(result.Assets);
        Assert.Equal(job.JobId, asset.JobId);
        Assert.Equal("1", asset.SourceRecordId);
        Assert.Equal("Liander", asset.Operator);
        Assert.Equal(28992, asset.Geometry.SRID);

        var error = Assert.Single(result.Quarantine);
        Assert.Equal(job.JobId, error.JobId);
        Assert.Equal("2", error.SourceRecordId);
        Assert.Equal("GEOMETRY_PATHS_MISSING", error.ReasonCode);

        Assert.Equal(
            result.Read,
            result.Assets.Count + result.Quarantine.Count);
        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.Null(job.FinishedAt);
    }

    [Fact]
    public async Task EmptySourceReturnsAnEmptyResult()
    {
        var handler = FixedHandler();
        using var client = new HttpClient(handler);
        var executor = new LianderJobExecutor(new LianderConnector(client));
        var job = NewJob();

        var result = await executor.ExecuteAsync(job);

        Assert.Equal(job.JobId, result.JobId);
        Assert.Equal(0, result.Read);
        Assert.Empty(result.Assets);
        Assert.Empty(result.Quarantine);
        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.Null(job.FinishedAt);
    }

    [Fact]
    public async Task HttpFailureIsPropagatedWithoutClosingTheJob()
    {
        var handler = FixedHandler(
            "{}", HttpStatusCode.ServiceUnavailable);
        using var client = new HttpClient(handler);
        var executor = new LianderJobExecutor(new LianderConnector(client));
        var job = NewJob();

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            executor.ExecuteAsync(job));

        Assert.Equal(1, handler.Calls);
        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.Null(job.FinishedAt);
    }

    [Fact]
    public async Task AlreadyCancelledTokenPreventsSourceRequest()
    {
        var handler = FixedHandler();
        using var client = new HttpClient(handler);
        var executor = new LianderJobExecutor(new LianderConnector(client));
        var job = NewJob();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            executor.ExecuteAsync(job, cancellation.Token));

        Assert.Equal(0, handler.Calls);
        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.Null(job.FinishedAt);
    }

    [Fact]
    public async Task CancellationDuringSourceRequestIsPropagated()
    {
        using var cancellation = new CancellationTokenSource();

        var handler = new StubHandler(token =>
        {
            cancellation.Cancel();
            token.ThrowIfCancellationRequested();
            return JsonResponse(EmptyJson);
        });

        using var client = new HttpClient(handler);
        var executor = new LianderJobExecutor(new LianderConnector(client));
        var job = NewJob();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            executor.ExecuteAsync(job, cancellation.Token));

        Assert.Equal(1, handler.Calls);
        Assert.True(cancellation.IsCancellationRequested);
        Assert.Equal(ImportJobStatus.Running, job.Status);
        Assert.Null(job.FinishedAt);
    }

    private static ImportJob NewJob(
        ImportJobStatus status = ImportJobStatus.Running,
        string operatorName = "Liander",
        string dataset = "Liander_Open_Data_Elektra/112")
    {
        var job = new ImportJob(operatorName, dataset, SubmittedAt);

        if (status != ImportJobStatus.Queued)
        {
            job.Start(SubmittedAt.AddMinutes(1));
        }

        var finishedAt = SubmittedAt.AddMinutes(2);

        switch (status)
        {
            case ImportJobStatus.Succeeded:
                job.Succeed(finishedAt);
                break;
            case ImportJobStatus.Failed:
                job.Fail(finishedAt);
                break;
            case ImportJobStatus.Cancelled:
                job.Cancel(finishedAt);
                break;
        }

        return job;
    }

    private static StubHandler FixedHandler(
        string json = EmptyJson,
        HttpStatusCode status = HttpStatusCode.OK)
    {
        return new StubHandler(_ => JsonResponse(json, status));
    }

    private static HttpResponseMessage JsonResponse(
        string json,
        HttpStatusCode status = HttpStatusCode.OK)
    {
        return new HttpResponseMessage(status)
        {
            Content = new StringContent(
                json, Encoding.UTF8, "application/json")
        };
    }

    private sealed class StubHandler(
        Func<CancellationToken, HttpResponseMessage> respond)
        : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Calls++;
            cancellationToken.ThrowIfCancellationRequested();

            return Task.FromResult(respond(cancellationToken));
        }
    }
}
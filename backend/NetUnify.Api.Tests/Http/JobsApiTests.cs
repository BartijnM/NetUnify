using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using NetUnify.Api.Models;
using NetUnify.Api.Persistence;
using NetUnify.Api.Tests.Execution;
using NetUnify.Api.Tests.Persistence;

namespace NetUnify.Api.Tests.Http;

public sealed class JobsApiTests
{
    private const string Jobs = "/api/v1/jobs";
    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();
    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        var json = await Json(response);
        Assert.Equal(code, json.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("traceId").GetString()));
        Assert.False(json.TryGetProperty("exception", out _));
    }
    private static Task<HttpResponseMessage> Submit(HttpClient client, string key = "request-1",
        string profile = "liander-lv-sample")
    {
        var message = new HttpRequestMessage(HttpMethod.Post, Jobs)
        {
            Content = JsonContent.Create(new { sourceProfile = profile })
        };
        message.Headers.Add("Idempotency-Key", key);
        return client.SendAsync(message);
    }

    [Theory]
    [InlineData("GET", "/api/v1/jobs")]
    [InlineData("GET", "/api/v1/sources")]
    [InlineData("POST", "/api/v1/jobs")]
    [InlineData("GET", "/api/v1/jobs/00000000-0000-0000-0000-000000000001/exports/assets")]
    public async Task AnonymousRequestsAreDenied(string method, string url)
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync(role: null, csrf: false);
        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), url));
        await AssertProblem(response, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
        Assert.Empty(await db.Repository.GetJobsAsync());
    }

    [Theory]
    [InlineData("/api/v1/jobs")]
    [InlineData("/api/v1/jobs/00000000-0000-0000-0000-000000000001/cancel")]
    [InlineData("/api/v1/jobs/00000000-0000-0000-0000-000000000001/retry")]
    public async Task AnalystCannotMutate(string path)
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");
        using var response = await client.PostAsync(path, JsonContent.Create(new { sourceProfile = "liander-lv-sample" }));
        await AssertProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Empty(await db.Repository.GetJobsAsync());
    }

    [Theory]
    [InlineData("Other", "user")]
    [InlineData("Admin", "")]
    public async Task WrongRoleOrMissingActorIsDenied(string role, string actor)
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync(role, actor, csrf: false);
        using var response = await client.GetAsync(Jobs);
        await AssertProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task ProductionIgnoresTestHeadersAndHealthStaysAnonymous()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db, testAuth: false, environment: "Production");
        using var client = await app.ClientAsync();
        using var response = await Submit(client);
        await AssertProblem(response, HttpStatusCode.Unauthorized, "UNAUTHORIZED");
        using var live = await client.GetAsync("/health/live");
        using var ready = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
    }

    [Fact]
    public async Task CsrfIsRequiredAndBoundToTheIdentity()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var missing = await app.ClientAsync(csrf: false);
        using var missingResponse = await Submit(missing);
        await AssertProblem(missingResponse, HttpStatusCode.BadRequest, "CSRF_INVALID");
        using var changed = await app.ClientAsync(actor: "first");
        changed.DefaultRequestHeaders.Remove("X-Test-Actor");
        changed.DefaultRequestHeaders.Add("X-Test-Actor", "second");
        using var changedResponse = await Submit(changed);
        await AssertProblem(changedResponse, HttpStatusCode.BadRequest, "CSRF_INVALID");
        Assert.Empty(await db.Repository.GetJobsAsync());
    }

    [Fact]
    public async Task JobsAreRealAndAcceptanceIsIdempotentAndDurable()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var admin = await app.ClientAsync();
        using var empty = await admin.GetAsync(Jobs);
        Assert.Empty((await Json(empty)).GetProperty("items").EnumerateArray());
        var responses = await Task.WhenAll(Submit(admin), Submit(admin));
        try
        {
            Assert.All(responses, response => Assert.Equal(HttpStatusCode.Accepted, response.StatusCode));
            var first = await Json(responses[0]);
            var repeat = await Json(responses[1]);
            var id = first.GetProperty("jobId").GetGuid();
            Assert.Equal(id, repeat.GetProperty("jobId").GetGuid());
            Assert.Equal(Jobs + "/" + id, responses[0].Headers.Location!.OriginalString);
            Assert.Equal("queued", first.GetProperty("status").GetString());
            Assert.Null(first.GetProperty("counts").GetString());
            Assert.NotNull(await db.Repository.GetJobAsync(id));
            using var analyst = await app.ClientAsync("Analyst");
            var detail = await analyst.GetFromJsonAsync<JsonElement>(Jobs + "/" + id);
            Assert.Equal("liander-lv-sample", detail.GetProperty("sourceProfile").GetString());
            Assert.False(detail.GetProperty("resultAvailable").GetBoolean());
            Assert.False(detail.TryGetProperty("claimToken", out _));
            Assert.False(detail.TryGetProperty("actorId", out _));
        }
        finally { foreach (var response in responses) response.Dispose(); }
        Assert.Single(await db.Repository.GetJobsAsync());
    }

    [Fact]
    public async Task IdempotencyConflictQueueLimitAndActorScopeHaveCorrectStatuses()
    {
        await using var db = await PersistenceFixture.CreateAsync(queueCapacity: 1);
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync();
        using var first = await Submit(client);
        using var repeat = await Submit(client);
        Assert.Equal(HttpStatusCode.Accepted, repeat.StatusCode);
        using var conflict = await Submit(client, profile: "enexis-mv-sample");
        await AssertProblem(conflict, HttpStatusCode.Conflict, "IDEMPOTENCY_CONFLICT");
        using var full = await Submit(client, "other");
        await AssertProblem(full, HttpStatusCode.TooManyRequests, "QUEUE_FULL");
        Assert.Equal("10", full.Headers.GetValues("Retry-After").Single());
        using var actor = await app.ClientAsync(actor: "different-admin");
        using var actorFull = await Submit(actor);
        await AssertProblem(actorFull, HttpStatusCode.TooManyRequests, "QUEUE_FULL");
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"sourceProfile\":null}")]
    [InlineData("{\"sourceProfile\":\"liander-lv-sample\",\"selection\":{\"bbox\":[0,0,1,1]}}")]
    [InlineData("broken json")]
    public async Task InvalidInputIsSafeProblemDetails(string input)
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync();
        using var message = new HttpRequestMessage(HttpMethod.Post, Jobs)
        {
            Content = new StringContent(input, Encoding.UTF8, "application/json")
        };
        message.Headers.Add("Idempotency-Key", "input");
        using var response = await client.SendAsync(message);
        await AssertProblem(response, HttpStatusCode.BadRequest, "INVALID_REQUEST");
        Assert.Empty(await db.Repository.GetJobsAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("with space")]
    [InlineData("")]
    public async Task InvalidIdempotencyHeaderDoesNotCreateJob(string? key)
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, Jobs)
        {
            Content = JsonContent.Create(new { sourceProfile = "liander-lv-sample" })
        };
        if (key is not null) request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        using var response = await client.SendAsync(request);
        await AssertProblem(response, HttpStatusCode.BadRequest, "INVALID_IDEMPOTENCY_KEY");
    }

    [Fact]
    public async Task UnknownSourceAndWrongMappingAreRejected()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync();
        using var unknown = await Submit(client, profile: "national-all");
        await AssertProblem(unknown, HttpStatusCode.BadRequest, "SOURCE_UNAVAILABLE");
        using var request = new HttpRequestMessage(HttpMethod.Post, Jobs)
        {
            Content = JsonContent.Create(new { sourceProfile = "liander-lv-sample", mappingVersion = "outdated" })
        };
        request.Headers.Add("Idempotency-Key", "mapping");
        using var mapping = await client.SendAsync(request);
        await AssertProblem(mapping, HttpStatusCode.Conflict, "MAPPING_VERSION_UNSUPPORTED");
        Assert.Empty(await db.Repository.GetJobsAsync());
    }

    [Fact]
    public async Task CatalogReturnsThreeLimitedProfilesAndMissingStedinIsVisible()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");
        var catalog = await client.GetFromJsonAsync<JsonElement>("/api/v1/sources");
        var items = catalog.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(6, items.Length);
        Assert.Equal(new[] { "Liander", "Enexis", "Stedin", "Liander", "Enexis", "Stedin" },
            items.Select(item => item.GetProperty("operator").GetString()));
        Assert.False(items[2].GetProperty("available").GetBoolean());
        Assert.Equal("SOURCE_FILES_MISSING", items[2].GetProperty("unavailableReason").GetString());
        Assert.Equal(3, items[2].GetProperty("selection").GetProperty("limit").GetInt32());
        Assert.True(items[0].GetProperty("preservesFullGeometry").GetBoolean());
        Assert.All(items[..3], item => Assert.False(item.GetProperty("areaSelection").GetBoolean()));
        Assert.All(items[3..], item =>
        {
            Assert.True(item.GetProperty("areaSelection").GetBoolean());
            Assert.Equal(25, item.GetProperty("areaLimits").GetProperty("maxAreaKm2").GetDouble());
            Assert.Equal(5000, item.GetProperty("areaLimits").GetProperty("maxRecords").GetInt32());
            Assert.Equal("area", item.GetProperty("selection").GetProperty("kind").GetString());
        });
        Assert.False(items[5].GetProperty("available").GetBoolean());
        Assert.Equal(items[0].GetProperty("mappingVersion").GetString(),
            items[3].GetProperty("mappingVersion").GetString());
    }

    [Fact]
    public async Task CancelAndRetryPreserveAttemptHistory()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        var job = await db.SubmitAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync();
        using var cancelled = await client.PostAsync(Jobs + "/" + job.Job.JobId + "/cancel", null);
        Assert.Equal(HttpStatusCode.Accepted, cancelled.StatusCode);
        Assert.Equal("cancelled", (await Json(cancelled)).GetProperty("status").GetString());
        using var repeated = await client.PostAsync(Jobs + "/" + job.Job.JobId + "/cancel", null);
        Assert.Equal(HttpStatusCode.Accepted, repeated.StatusCode);
        var retryPath = Jobs + "/" + job.Job.JobId + "/retry";
        using var retryRequest = new HttpRequestMessage(HttpMethod.Post, retryPath);
        retryRequest.Headers.Add("Idempotency-Key", "retry");
        using var retry = await client.SendAsync(retryRequest);
        Assert.Equal(HttpStatusCode.Accepted, retry.StatusCode);
        var next = await Json(retry);
        Assert.NotEqual(job.Job.JobId, next.GetProperty("jobId").GetGuid());
        Assert.Equal(job.Job.JobId, next.GetProperty("retryOf").GetGuid());
        using var repeatRequest = new HttpRequestMessage(HttpMethod.Post, retryPath);
        repeatRequest.Headers.Add("Idempotency-Key", "retry");
        using var repeat = await client.SendAsync(repeatRequest);
        Assert.Equal(next.GetProperty("jobId").GetGuid(), (await Json(repeat)).GetProperty("jobId").GetGuid());
        Assert.Equal(ImportJobStatus.Cancelled, (await db.Repository.GetJobAsync(job.Job.JobId))!.Status);
    }

    [Theory]
    [InlineData("/cancel")]
    [InlineData("/retry")]
    [InlineData("/errors")]
    [InlineData("/audit")]
    [InlineData("/exports/assets")]
    [InlineData("/exports/errors")]
    [InlineData("")]
    public async Task UnknownJobGives404(string suffix)
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync();
        using var request = new HttpRequestMessage(suffix is "/cancel" or "/retry" ? HttpMethod.Post : HttpMethod.Get,
            Jobs + "/" + Guid.NewGuid() + suffix);
        request.Headers.Add("Idempotency-Key", "unknown");
        using var response = await client.SendAsync(request);
        await AssertProblem(response, HttpStatusCode.NotFound, "JOB_NOT_FOUND");
    }

    [Fact]
    public async Task RunningCancelIsRequestAndSuccessfulJobCannotBeCancelledOrRetried()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        var claim = await db.ClaimAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync();
        using var cancel = await client.PostAsync(Jobs + "/" + claim.Job.JobId + "/cancel", null);
        var request = await Json(cancel);
        Assert.Equal("running", request.GetProperty("status").GetString());
        Assert.True(request.GetProperty("cancelRequested").GetBoolean());
        await db.Repository.AcknowledgeCancellationAsync(claim, PersistenceFixture.FinishAt(claim));
        db.Clock.Set(PersistenceFixture.FinishAt(claim));
        var success = await db.ClaimAsync(at: db.Clock.GetUtcNow());
        await db.Repository.CompleteAsync(success, PersistenceFixture.Result(success),
            PersistenceFixture.Metadata(success), PersistenceFixture.FinishAt(success));
        using var tooLate = await client.PostAsync(Jobs + "/" + success.Job.JobId + "/cancel", null);
        await AssertProblem(tooLate, HttpStatusCode.Conflict, "CANCEL_TOO_LATE");
        using var retryRequest = new HttpRequestMessage(HttpMethod.Post, Jobs + "/" + success.Job.JobId + "/retry");
        retryRequest.Headers.Add("Idempotency-Key", "invalid-retry");
        using var retry = await client.SendAsync(retryRequest);
        await AssertProblem(retry, HttpStatusCode.Conflict, "INVALID_JOB_STATE");
    }

    [Fact]
    public async Task HttpSubmissionRunsThroughTheRealWorkerAndBecomesExportable()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db, worker: true);
        using var client = await app.ClientAsync();
        using var response = await Submit(client);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var id = (await Json(response)).GetProperty("jobId").GetGuid();
        await WorkerFixture.UntilAsync(async () =>
            (await db.Repository.GetJobAsync(id))!.Status == ImportJobStatus.Succeeded);
        var detail = await client.GetFromJsonAsync<JsonElement>(Jobs + "/" + id);
        Assert.True(detail.GetProperty("resultAvailable").GetBoolean());
        using var export = await client.GetAsync(Jobs + "/" + id + "/exports/assets");
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
    }
}

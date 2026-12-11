using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NetUnify.Api.Mapping;
using NetUnify.Api.Models;
using NetUnify.Api.Persistence;
using NetUnify.Api.Tests.Persistence;

namespace NetUnify.Api.Tests.Http;

/// <summary>
/// B06: import van een vrij gekozen gebied. Aanvragen met een WGS84-bbox, omrekening naar een RD-gebied in hele
/// meters, grenzen (25 km²), idempotentie en retry. Tijdelijke SQLite-databases, geen bronaanroepen.
/// </summary>
public sealed class AreaImportApiTests
{
    private const string Jobs = "/api/v1/jobs";
    // Bij Utrecht: ca. 2,0 × 2,2 km.
    private static readonly double[] Utrecht = [5.10, 52.08, 5.13, 52.10];

    private static Task<HttpResponseMessage> Submit(HttpClient client, string profile, double[]? bbox,
        string key = "area-1")
    {
        var message = new HttpRequestMessage(HttpMethod.Post, Jobs)
        {
            Content = JsonContent.Create(bbox is null ? new { sourceProfile = profile } : (object)new { sourceProfile = profile, bbox })
        };
        message.Headers.Add("Idempotency-Key", key);
        return client.SendAsync(message);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await Json(response)).GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("liander-lv-gebied")]
    [InlineData("enexis-mv-gebied")]
    [InlineData("stedin-mv-gebied")]
    public async Task AreaJobStoresTheCoveringRdAreaInWholeMeters(string profile)
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync();
        using var response = await Submit(client, profile, Utrecht);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var job = await Json(response);
        Assert.Equal(profile, job.GetProperty("sourceProfile").GetString());
        var selection = job.GetProperty("selection");
        Assert.Equal("bbox", selection.GetProperty("kind").GetString());
        Assert.Equal("EPSG:28992", selection.GetProperty("crs").GetString());
        var bbox = selection.GetProperty("bbox").EnumerateArray().Select(v => v.GetInt64()).ToArray();
        var envelope = RdToWgs84Transformer.Wgs84BoxToRd(Utrecht[0], Utrecht[1], Utrecht[2], Utrecht[3]).EnvelopeInternal;
        Assert.Equal(new[]
        {
            (long)Math.Floor(envelope.MinX), (long)Math.Floor(envelope.MinY),
            (long)Math.Ceiling(envelope.MaxX), (long)Math.Ceiling(envelope.MaxY)
        }, bbox);
        var areaKm2 = (bbox[2] - bbox[0]) * (double)(bbox[3] - bbox[1]) / 1e6;
        Assert.InRange(areaKm2, 3.5, 5.5);
        var stored = Assert.Single(await db.Repository.GetJobsAsync());
        Assert.Equal(RdArea.Create(bbox[0], bbox[1], bbox[2], bbox[3]).ToSelectionJson(), stored.SelectionJson);
    }

    [Theory]
    [InlineData("liander-lv-gebied", null, "AREA_REQUIRED")]
    [InlineData("liander-lv-sample", "utrecht", "AREA_NOT_ALLOWED")]
    [InlineData("stedin-mv-sample", "utrecht", "AREA_NOT_ALLOWED")]
    [InlineData("enexis-mv-gebied", "groot", "AREA_TOO_LARGE")]
    [InlineData("enexis-mv-gebied", "omgekeerd", "INVALID_BBOX")]
    [InlineData("enexis-mv-gebied", "buitenland", "INVALID_BBOX")]
    [InlineData("enexis-mv-gebied", "klein", "INVALID_BBOX")]
    [InlineData("enexis-mv-gebied", "drie", "INVALID_BBOX")]
    public async Task InvalidAreaRequestsAreRefusedWithoutAJob(string profile, string? kind, string code)
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync();
        double[]? bbox = kind switch
        {
            null => null,
            "utrecht" => Utrecht,
            "groot" => [5.0, 52.0, 5.2, 52.1], // ca. 13,7 × 11,1 km
            "omgekeerd" => [5.13, 52.08, 5.10, 52.10],
            "buitenland" => [2.0, 52.0, 2.03, 52.02],
            "klein" => [5.1, 52.08, 5.1001, 52.08005], // ca. 7 × 6 m
            _ => [5.10, 52.08, 5.13]
        };
        using var response = await Submit(client, profile, bbox);
        await AssertProblem(response, HttpStatusCode.BadRequest, code);
        Assert.Empty(await db.Repository.GetJobsAsync());
    }

    [Fact]
    public async Task SameKeyAndAreaIsIdempotentButAnotherAreaConflicts()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync();
        using var first = await Submit(client, "liander-lv-gebied", Utrecht);
        using var repeat = await Submit(client, "liander-lv-gebied", Utrecht);
        Assert.Equal((await Json(first)).GetProperty("jobId").GetGuid(), (await Json(repeat)).GetProperty("jobId").GetGuid());
        using var other = await Submit(client, "liander-lv-gebied", [5.11, 52.08, 5.14, 52.10]);
        await AssertProblem(other, HttpStatusCode.Conflict, "IDEMPOTENCY_CONFLICT");
        using var newKey = await Submit(client, "liander-lv-gebied", [5.11, 52.08, 5.14, 52.10], "area-2");
        Assert.Equal(HttpStatusCode.Accepted, newKey.StatusCode);
        Assert.Equal(2, (await db.Repository.GetJobsAsync()).Count);
    }

    [Fact]
    public async Task AnalystCannotStartAnAreaImport()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");
        using var response = await Submit(client, "stedin-mv-gebied", Utrecht);
        await AssertProblem(response, HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Empty(await db.Repository.GetJobsAsync());
    }

    [Fact]
    public async Task RetryOfAnAreaJobKeepsItsArea()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        var area = RdArea.Create(136000, 455000, 137000, 456500);
        var first = await db.SubmitAsync(profile: "stedin-mv-gebied", area: area);
        await db.Repository.RequestCancellationAsync(first.Job.JobId, db.Actor, PersistenceFixture.Now.AddSeconds(1));
        var retry = await db.Repository.RetryAsync(first.Job.JobId, db.Actor, "retry", PersistenceFixture.Now.AddSeconds(2));
        Assert.Equal(first.Job.JobId, retry.Job.RetryOf);
        Assert.Equal(area.ToSelectionJson(), retry.Job.SelectionJson);
        Assert.Equal("stedin-mv-gebied", retry.Job.SourceProfile);
    }

    [Fact]
    public async Task RepositoryRequiresAnAreaOnlyForAreaProfiles()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        var missing = await Assert.ThrowsAsync<JobStorageException>(() => db.Repository.SubmitAsync(
            new JobSubmission("enexis-mv-gebied", db.Actor, "k1"), PersistenceFixture.Now));
        Assert.Equal("AREA_REQUIRED", missing.Code);
        var notAllowed = await Assert.ThrowsAsync<JobStorageException>(() => db.Repository.SubmitAsync(
            new JobSubmission("enexis-mv-sample", db.Actor, "k2", Area: PersistenceFixture.TestArea), PersistenceFixture.Now));
        Assert.Equal("AREA_NOT_ALLOWED", notAllowed.Code);
        Assert.Empty(await db.Repository.GetJobsAsync());
    }

    [Theory]
    [InlineData(0, 0, 0, 0, "INVALID_BBOX")]
    [InlineData(100000, 450000, 100009, 451000, "INVALID_BBOX")] // zijde < 10 m
    [InlineData(-8000, 450000, -7000, 451000, "INVALID_BBOX")] // buiten het RD-domein
    [InlineData(100000, 450000, 105001, 455000, "AREA_TOO_LARGE")] // 25,005 km²
    public void RdAreaRejectsInvalidAreas(long minX, long minY, long maxX, long maxY, string code)
    {
        var error = Assert.Throws<JobStorageException>(() => RdArea.Create(minX, minY, maxX, maxY));
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public void RdAreaAcceptsExactly25SquareKilometresAndRoundsOutward()
    {
        Assert.Equal(25, RdArea.Create(100000, 450000, 105000, 455000).AreaKm2);
        var covering = RdArea.Covering(new NetTopologySuite.Geometries.Envelope(100000.2, 100999.1, 450000.9, 450500.0));
        Assert.Equal(new RdArea(100000, 450000, 101000, 450500), covering);
        Assert.Equal(covering, RdArea.FromSelectionJson(covering.ToSelectionJson()));
        Assert.Null(RdArea.FromSelectionJson("""{"kind":"bbox","crs":"EPSG:28992","bbox":[1.5,2,3,4]}"""));
        Assert.Null(RdArea.FromSelectionJson("not json"));
    }
}

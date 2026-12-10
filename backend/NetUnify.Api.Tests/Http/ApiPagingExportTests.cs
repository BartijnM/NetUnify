using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using NetUnify.Api.Http;
using NetUnify.Api.Models;
using NetUnify.Api.Tests.Persistence;

namespace NetUnify.Api.Tests.Http;

public sealed class ApiPagingExportTests
{
    private static async Task<JsonElement> Get(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task KeysetPaginationHandlesEqualTimestampsWithoutGaps()
    {
        await using var db = await PersistenceFixture.CreateAsync(queueCapacity: 100);
        var ids = new HashSet<Guid>();
        for (var i = 0; i < 21; i++) ids.Add((await db.SubmitAsync()).Job.JobId);
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");
        var seen = new List<Guid>();
        string? cursor = null;
        do
        {
            var page = await Get(client, "/api/v1/jobs?limit=4" +
                (cursor is null ? "" : "&cursor=" + Uri.EscapeDataString(cursor)));
            var items = page.GetProperty("items").EnumerateArray().ToArray();
            Assert.InRange(items.Length, 1, 4);
            seen.AddRange(items.Select(item => item.GetProperty("jobId").GetGuid()));
            cursor = page.GetProperty("nextCursor").GetString();
        } while (cursor is not null);
        Assert.Equal(ids.Count, seen.Distinct().Count());
        Assert.Equal(ids.OrderBy(id => id.ToString("D"), StringComparer.Ordinal),
            seen.OrderBy(id => id.ToString("D"), StringComparer.Ordinal));
        Assert.Equal(seen.OrderBy(id => id.ToString("D"), StringComparer.Ordinal), seen);
    }

    [Fact]
    public async Task FiltersAreAppliedAndCursorRejectsChangedContextTamperingAndExpiry()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await db.SubmitAsync(profile: "enexis-mv-sample");
        await db.SubmitAsync(profile: "enexis-mv-sample");
        await db.SubmitAsync(profile: "liander-lv-sample");
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");
        var first = await Get(client, "/api/v1/jobs?limit=1&operator=ENEXIS&status=queued");
        Assert.Equal("Enexis", first.GetProperty("items")[0].GetProperty("operator").GetString());
        var token = first.GetProperty("nextCursor").GetString()!;
        foreach (var query in new[]
        {
            "limit=2&operator=Enexis&status=queued&cursor=" + Uri.EscapeDataString(token),
            "limit=1&operator=Liander&status=queued&cursor=" + Uri.EscapeDataString(token),
            "limit=1&operator=Enexis&status=failed&cursor=" + Uri.EscapeDataString(token),
            "limit=1&operator=Enexis&status=queued&cursor=" + Uri.EscapeDataString("tampered-" + token)
        })
        {
            using var invalid = await client.GetAsync("/api/v1/jobs?" + query);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            Assert.Equal("INVALID_CURSOR", (await invalid.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        }
        using var other = await app.ClientAsync("Analyst", "different-reader");
        using var bound = await other.GetAsync("/api/v1/jobs?limit=1&operator=Enexis&status=queued&cursor=" + Uri.EscapeDataString(token));
        Assert.Equal(HttpStatusCode.BadRequest, bound.StatusCode);
        db.Clock.Set(db.Clock.GetUtcNow().AddMinutes(31));
        using var expired = await client.GetAsync("/api/v1/jobs?limit=1&operator=Enexis&status=queued&cursor=" + Uri.EscapeDataString(token));
        Assert.Equal(HttpStatusCode.BadRequest, expired.StatusCode);
    }

    [Theory]
    [InlineData("limit=0")]
    [InlineData("limit=201")]
    [InlineData("limit=abc")]
    [InlineData("limit=1&limit=2")]
    [InlineData("status=99")]
    [InlineData("operator=Unknown")]
    [InlineData("bbox=1,2,3,4")]
    public async Task InvalidReadQueriesAreSafeBadRequest(string query)
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");
        using var response = await client.GetAsync("/api/v1/jobs?" + query);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("INVALID_REQUEST", body.GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("%20")]
    public async Task ExplicitEmptyCursorIsRejected(string cursor)
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");
        using var response = await client.GetAsync("/api/v1/jobs?cursor=" + cursor);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("INVALID_CURSOR", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task ErrorsAndAuditArePagedAndExportsKeepFullGeometry()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        var claim = await db.ClaimAsync();
        var original = PersistenceFixture.Result(claim);
        var result = original with
        {
            Read = 6,
            Quarantine = Enumerable.Range(1, 5).Select(index =>
                new QuarantineRecord(claim.Job.JobId, index, "=SUM(1,2)", "GEOMETRY_PATHS_MISSING")).ToArray()
        };
        await db.Repository.CompleteAsync(claim, result, PersistenceFixture.Metadata(claim), PersistenceFixture.FinishAt(claim));
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");
        var path = "/api/v1/jobs/" + claim.Job.JobId;
        var numbers = new List<int>();
        string? token = null;
        do
        {
            var page = await Get(client, path + "/errors?limit=2" +
                (token is null ? "" : "&cursor=" + Uri.EscapeDataString(token)));
            numbers.AddRange(page.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("recordNumber").GetInt32()));
            token = page.GetProperty("nextCursor").GetString();
        } while (token is not null);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, numbers);
        var events = new List<string?>();
        token = null;
        do
        {
            var page = await Get(client, path + "/audit?limit=1" +
                (token is null ? "" : "&cursor=" + Uri.EscapeDataString(token)));
            events.AddRange(page.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("eventType").GetString()));
            token = page.GetProperty("nextCursor").GetString();
        } while (token is not null);
        Assert.Equal(3, events.Count);
        Assert.Contains("submitted", events);
        Assert.Contains("started", events);
        Assert.Contains("published", events);

        using var geojson = await client.GetAsync(path + "/exports/assets");
        Assert.Equal(HttpStatusCode.OK, geojson.StatusCode);
        Assert.Equal("application/geo+json", geojson.Content.Headers.ContentType!.MediaType);
        Assert.Contains(claim.Job.JobId.ToString(), geojson.Content.Headers.ContentDisposition!.FileName!);
        var collection = await geojson.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("FeatureCollection", collection.GetProperty("type").GetString());
        Assert.False(collection.TryGetProperty("crs", out _));
        var feature = collection.GetProperty("features")[0];
        Assert.Equal(claim.Job.JobId, feature.GetProperty("properties").GetProperty("jobId").GetGuid());
        Assert.Equal(claim.Job.MappingVersion, feature.GetProperty("properties").GetProperty("mappingVersion").GetString());
        Assert.Equal(JsonValueKind.Null, feature.GetProperty("properties").GetProperty("material").ValueKind);
        var coordinate = feature.GetProperty("geometry").GetProperty("coordinates")[0][0];
        Assert.InRange(coordinate[0].GetDouble(), 3, 8);
        Assert.InRange(coordinate[1].GetDouble(), 50, 54);
        Assert.Equal(original.Assets[0].Geometry.Coordinate.X,
            (await db.Repository.GetResultAsync(claim.Job.JobId))!.Assets[0].Geometry.Coordinate.X);

        using var csv = await client.GetAsync(path + "/exports/errors");
        Assert.Equal("text/csv", csv.Content.Headers.ContentType!.MediaType);
        var text = await csv.Content.ReadAsStringAsync();
        Assert.StartsWith("jobId,recordNumber,sourceRecordId,reasonCode\r\n", text);
        Assert.Contains("\"'=SUM(1,2)\"", text);
        Assert.Equal(7, text.Split("\r\n").Length);
    }

    [Fact]
    public async Task EmptySuccessAndFailedAttemptsHaveHonestExports()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        var claim = await db.ClaimAsync();
        await db.Repository.CompleteAsync(claim,
            new ImportResult(claim.Job.JobId, claim.Job.MappingVersion, 0, Array.Empty<Asset>(), Array.Empty<QuarantineRecord>()),
            PersistenceFixture.Metadata(claim), PersistenceFixture.FinishAt(claim));
        db.Clock.Set(PersistenceFixture.FinishAt(claim));
        var failed = await db.ClaimAsync(at: db.Clock.GetUtcNow());
        await db.Repository.FailAsync(failed, "SOURCE_HTTP_ERROR", db.Clock.GetUtcNow());
        var queued = await db.SubmitAsync(at: db.Clock.GetUtcNow());
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");
        var empty = await Get(client, "/api/v1/jobs/" + claim.Job.JobId + "/exports/assets");
        Assert.Empty(empty.GetProperty("features").EnumerateArray());
        using var errors = await client.GetAsync("/api/v1/jobs/" + failed.Job.JobId + "/exports/errors");
        Assert.Equal("jobId,recordNumber,sourceRecordId,reasonCode\r\n", await errors.Content.ReadAsStringAsync());
        foreach (var id in new[] { failed.Job.JobId, queued.Job.JobId })
        {
            using var unavailable = await client.GetAsync("/api/v1/jobs/" + id + "/exports/assets");
            Assert.Equal(HttpStatusCode.Conflict, unavailable.StatusCode);
        }
        using var waiting = await client.GetAsync("/api/v1/jobs/" + queued.Job.JobId + "/exports/errors");
        Assert.Equal(HttpStatusCode.Conflict, waiting.StatusCode);
    }

    [Theory]
    [InlineData("=1+2", "\"'=1+2\"")]
    [InlineData("  +1", "\"'  +1\"")]
    [InlineData("\t@SUM(A1)", "\"'\t@SUM(A1)\"")]
    [InlineData("a,\"b\"\r\nc", "\"a,\"\"b\"\"\r\nc\"")]
    [InlineData("", "\"\"")]
    public void CsvCellsAreQuotedAndFormulaProtected(string input, string expected) =>
        Assert.Equal(expected, JobExports.Cell(input));

    [Fact]
    public async Task CursorsRemainUsableAfterNewApplicationInstance()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await db.SubmitAsync();
        await db.SubmitAsync();
        var keys = Path.Combine(Path.GetTempPath(), "NetUnify.Api.Keys", Guid.NewGuid().ToString("N"));
        try
        {
            string token;
            Guid first;
            await using (var app = new ApiFixture(db, keyDirectory: keys))
            {
                using var client = await app.ClientAsync("Analyst");
                var page = await Get(client, "/api/v1/jobs?limit=1");
                first = page.GetProperty("items")[0].GetProperty("jobId").GetGuid();
                token = page.GetProperty("nextCursor").GetString()!;
            }
            await using (var app = new ApiFixture(db, keyDirectory: keys))
            {
                using var client = await app.ClientAsync("Analyst");
                var page = await Get(client, "/api/v1/jobs?limit=1&cursor=" + Uri.EscapeDataString(token));
                Assert.NotEqual(first, page.GetProperty("items")[0].GetProperty("jobId").GetGuid());
                Assert.Equal(JsonValueKind.Null, page.GetProperty("nextCursor").ValueKind);
            }
        }
        finally
        {
            if (Directory.Exists(keys))
            {
                var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "NetUnify.Api.Keys")) + Path.DirectorySeparatorChar;
                if (!Path.GetFullPath(keys).StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Unexpected test cleanup directory.");
                foreach (var file in Directory.GetFiles(keys)) File.Delete(file);
                Directory.Delete(keys);
            }
        }
    }

    [Fact]
    public async Task ReadinessFailsSafelyWhileLivenessDoesNotUseTheDatabase()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync(role: null, csrf: false);
        using (var good = await client.GetAsync("/health/ready")) Assert.Equal(HttpStatusCode.OK, good.StatusCode);
        await using (var context = db.Factory.CreateDbContext()) await context.Database.EnsureDeletedAsync();
        using var ready = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Equal("STORAGE_UNAVAILABLE", (await ready.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        using var live = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
    }
}

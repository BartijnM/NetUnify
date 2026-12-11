using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NetTopologySuite.Geometries;
using NetUnify.Api.Mapping;
using NetUnify.Api.Models;
using NetUnify.Api.Persistence;
using NetUnify.Api.Tests.Persistence;

namespace NetUnify.Api.Tests.Http;

/// <summary>
/// B05: assets- en inzichten-API op tijdelijke SQLite-databases met vaste fixture-assets.
/// Geen live bronaanroepen.
/// </summary>
public sealed class AssetsInsightsApiTests
{
    private static readonly GeometryFactory Rd = new(new PrecisionModel(), 28992);

    private sealed record FixtureAsset(string SourceRecordId, Coordinate[] Path,
        double? VoltageKv = null, string? Material = null);

    private static Coordinate[] Line(params double[] xy) =>
        Enumerable.Range(0, xy.Length / 2).Select(i => new Coordinate(xy[2 * i], xy[2 * i + 1])).ToArray();

    private static FixtureAsset At(string id, double x, double y) => new(id, Line(x, y, x + 10, y + 10));

    private static async Task<(JobClaim Claim, Guid[] AssetIds)> PublishAsync(PersistenceFixture db,
        string profile, IReadOnlyList<FixtureAsset> assets, IReadOnlyList<string>? quarantine = null,
        ImportQualityCounters? quality = null)
    {
        var claim = await db.ClaimAsync(profile, db.Clock.GetUtcNow());
        var voltageClass = ImportSourceProfile.Get(profile).VoltageClass;
        var dataset = PersistenceFixture.Dataset(claim);
        var mapped = assets.Select(a => new Asset(Guid.NewGuid(), claim.Job.Operator, dataset,
            a.SourceRecordId, "electricity", "cable", voltageClass, a.VoltageKv, a.Material,
            Rd.CreateMultiLineString(new[] { Rd.CreateLineString(a.Path) }), claim.Job.JobId)).ToArray();
        var errors = (quarantine ?? []).Select((reason, index) =>
            new QuarantineRecord(claim.Job.JobId, 1000 + index, "q" + index, reason)).ToArray();
        var result = new ImportResult(claim.Job.JobId, claim.Job.MappingVersion,
            mapped.Length + errors.Length, mapped, errors);
        Assert.Equal(JobCompletionOutcome.Succeeded, await db.Repository.CompleteAsync(claim, result,
            PersistenceFixture.Metadata(claim, quality), PersistenceFixture.FinishAt(claim)));
        db.Clock.Set(PersistenceFixture.FinishAt(claim).AddSeconds(1));
        return (claim, mapped.Select(a => a.AssetId).ToArray());
    }

    private static async Task<JsonElement> GetJson(HttpClient client, string path, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(expected, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static string Code(JsonElement problem) => problem.GetProperty("code").GetString()!;

    private static Guid[] SnapshotIds(JsonElement collection) => collection.GetProperty("metadata")
        .GetProperty("snapshots").EnumerateArray().Select(s => s.GetProperty("snapshotId").GetGuid()).ToArray();

    /// <summary>WGS84-bbox rond een RD-rechthoek, via de bestaande voorwaartse transformatie.</summary>
    private static string BboxAround(double minX, double minY, double maxX, double maxY)
    {
        var corners = RdToWgs84Transformer.ToWgs84(Rd.CreateMultiLineString(new[]
        {
            Rd.CreateLineString(Line(minX, minY, maxX, minY, maxX, maxY, minX, maxY))
        })).Coordinates;
        string F(double v) => v.ToString("R", CultureInfo.InvariantCulture);
        return string.Join(',', F(corners.Min(c => c.X)), F(corners.Min(c => c.Y)),
            F(corners.Max(c => c.X)), F(corners.Max(c => c.Y)));
    }

    [Fact]
    public async Task ReadRoutesRequireASessionAndAnswerHonestlyWithoutPublication()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var anonymous = await app.ClientAsync(role: null, csrf: false);
        foreach (var path in new[] { "/api/v1/assets", "/api/v1/insights" })
        {
            using var denied = await anonymous.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        }
        using var noReadRole = await app.ClientAsync("Viewer", csrf: false);
        foreach (var path in new[] { "/api/v1/assets", "/api/v1/insights" })
            Assert.Equal("FORBIDDEN", Code(await GetJson(noReadRole, path, HttpStatusCode.Forbidden)));
        using var reader = await app.ClientAsync("Analyst");
        using var response = await reader.GetAsync("/api/v1/assets");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/geo+json", response.Content.Headers.ContentType!.MediaType);
        Assert.False(response.Headers.Contains("Link"));
        var empty = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("FeatureCollection", empty.GetProperty("type").GetString());
        Assert.Empty(empty.GetProperty("features").EnumerateArray());
        Assert.Empty(SnapshotIds(empty));
        Assert.Equal(JsonValueKind.Null, empty.GetProperty("metadata").GetProperty("nextCursor").ValueKind);

        var insights = await GetJson(reader, "/api/v1/insights");
        Assert.Empty(insights.GetProperty("importQuality").EnumerateArray());
        var selection = insights.GetProperty("selection");
        Assert.Equal(0, selection.GetProperty("assetCount").GetInt64());
        Assert.Empty(selection.GetProperty("materials").EnumerateArray());
        Assert.Contains(selection.GetProperty("notes").EnumerateArray(), n => n.GetProperty("code").GetString() == "ZERO_DENOMINATOR");
        var combined = insights.GetProperty("density").GetProperty("combined");
        Assert.Equal("NO_SNAPSHOT", combined.GetProperty("nullReason").GetString());
        Assert.Equal(JsonValueKind.Null, combined.GetProperty("metersPerKm2").ValueKind);
        Assert.Contains("NO_PUBLISHED_SNAPSHOT", insights.GetProperty("notes").EnumerateArray().Select(n => n.GetString()));
    }

    [Fact]
    public async Task PagesStayOnPinnedSnapshotsWhenANewImportIsPublishedBetweenPages()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        var (_, lianderV1) = await PublishAsync(db, "liander-lv-sample",
            Enumerable.Range(1, 7).Select(i => At(i.ToString(CultureInfo.InvariantCulture), 210650 + i, 467800 + i)).ToArray());
        var (_, enexis) = await PublishAsync(db, "enexis-mv-sample",
            Enumerable.Range(1, 3).Select(i => At("e" + i, 252500 + i, 608250 + i)).ToArray());
        var expected = lianderV1.Concat(enexis).ToHashSet();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");

        var seen = new List<Guid>();
        Guid[]? pinned = null;
        string? next = null;
        var pages = 0;
        do
        {
            using var response = await client.GetAsync(next ?? "/api/v1/assets?limit=3");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var page = await response.Content.ReadFromJsonAsync<JsonElement>();
            pinned ??= SnapshotIds(page);
            Assert.Equal(pinned, SnapshotIds(page));
            seen.AddRange(page.GetProperty("features").EnumerateArray().Select(f => Guid.Parse(f.GetProperty("id").GetString()!)));
            next = null;
            if (response.Headers.TryGetValues("Link", out var links))
            {
                var link = Assert.Single(links);
                Assert.EndsWith(">; rel=\"next\"", link);
                Assert.Contains("limit=3", link);
                next = link[1..link.IndexOf('>')];
                Assert.Equal(page.GetProperty("metadata").GetProperty("nextCursor").GetString(),
                    Uri.UnescapeDataString(next[(next.IndexOf("cursor=", StringComparison.Ordinal) + 7)..]));
            }
            if (++pages == 1)
                // Een nieuwe geslaagde Liander-import publiceert tussen pagina 1 en 2.
                await PublishAsync(db, "liander-lv-sample", new[] { At("new-1", 210700, 467900), At("new-2", 210710, 467910) });
        } while (next is not null);

        Assert.Equal(4, pages);
        Assert.Equal(expected.Count, seen.Count);
        Assert.Equal(expected.OrderBy(id => id), seen.OrderBy(id => id));
        Assert.Equal(seen.OrderBy(id => id.ToString("D"), StringComparer.Ordinal), seen);

        var fresh = await GetJson(client, "/api/v1/assets?limit=200");
        Assert.NotEqual(pinned, SnapshotIds(fresh));
        var freshIds = fresh.GetProperty("features").EnumerateArray().Select(f => Guid.Parse(f.GetProperty("id").GetString()!)).ToArray();
        Assert.Equal(5, freshIds.Length);
        Assert.DoesNotContain(freshIds, lianderV1.Contains);
    }

    [Fact]
    public async Task AssetCursorIsBoundToFiltersActorLimitScopeAndExpiry()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await PublishAsync(db, "liander-lv-sample", new[] { At("1", 210700, 467900), At("2", 210710, 467910), At("3", 210720, 467920) });
        await db.SubmitAsync(at: db.Clock.GetUtcNow());
        await db.SubmitAsync(at: db.Clock.GetUtcNow());
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");
        var bbox = BboxAround(210600, 467800, 210800, 468000);
        var first = await GetJson(client, "/api/v1/assets?limit=1&operator=Liander&bbox=" + bbox);
        var token = Uri.EscapeDataString(first.GetProperty("metadata").GetProperty("nextCursor").GetString()!);
        var jobsToken = Uri.EscapeDataString((await GetJson(client, "/api/v1/jobs?limit=1")).GetProperty("nextCursor").GetString()!);

        Assert.Single((await GetJson(client, $"/api/v1/assets?limit=1&operator=liander&bbox={bbox}&cursor={token}"))
            .GetProperty("features").EnumerateArray());
        foreach (var query in new[]
        {
            $"limit=2&operator=Liander&bbox={bbox}&cursor={token}",
            $"limit=1&bbox={bbox}&cursor={token}",
            $"limit=1&operator=Liander&cursor={token}",
            $"limit=1&operator=Liander&bbox={bbox}&material=Koper&cursor={token}",
            $"limit=1&operator=Liander&bbox={bbox}&voltageClass=LV&cursor={token}",
            $"limit=1&operator=Liander&bbox={bbox}&cursor=x{token}",
            $"limit=1&operator=Liander&bbox={bbox}&cursor={jobsToken}"
        })
            Assert.Equal("INVALID_CURSOR", Code(await GetJson(client, "/api/v1/assets?" + query, HttpStatusCode.BadRequest)));
        using var other = await app.ClientAsync("Analyst", "another-reader");
        Assert.Equal("INVALID_CURSOR", Code(await GetJson(other,
            $"/api/v1/assets?limit=1&operator=Liander&bbox={bbox}&cursor={token}", HttpStatusCode.BadRequest)));
        db.Clock.Set(db.Clock.GetUtcNow().AddMinutes(31));
        Assert.Equal("INVALID_CURSOR", Code(await GetJson(client,
            $"/api/v1/assets?limit=1&operator=Liander&bbox={bbox}&cursor={token}", HttpStatusCode.BadRequest)));
    }

    [Theory]
    [InlineData("limit=0")]
    [InlineData("limit=1001")]
    [InlineData("limit=abc")]
    [InlineData("operator=Unknown")]
    [InlineData("voltageClass=HV")]
    [InlineData("jobId=not-a-guid")]
    [InlineData("material=%20")]
    [InlineData("operator=Liander&operator=Enexis")]
    [InlineData("sourceProfile=liander-lv-sample")]
    public async Task InvalidAssetQueriesAreSafeBadRequests(string query)
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");
        Assert.Equal("INVALID_REQUEST", Code(await GetJson(client, "/api/v1/assets?" + query, HttpStatusCode.BadRequest)));
        if (!query.StartsWith("limit", StringComparison.Ordinal))
            Assert.Equal("INVALID_REQUEST", Code(await GetJson(client, "/api/v1/insights?" + query, HttpStatusCode.BadRequest)));
    }

    [Theory]
    [InlineData("5.9,52,6")]
    [InlineData("5.9,52,5.95,52.05,1")]
    [InlineData("a,52,5.95,52.05")]
    [InlineData("NaN,52,5.95,52.05")]
    [InlineData("5.9,52,Infinity,52.05")]
    [InlineData("5.9,52,5.95,1e2")]
    [InlineData("5.9,%2052,5.95,52.05")]
    [InlineData("5.95,52,5.9,52.05")]
    [InlineData("5.9,52,5.9,52.05")]
    [InlineData("5.9,52.05,5.95,52")]
    [InlineData("2.95,52,3.02,52.05")]
    [InlineData("7.95,52,8.01,52.05")]
    [InlineData("5.9,49.99,5.95,50.05")]
    [InlineData("5.9,53.95,5.95,54.01")]
    [InlineData("-5.95,52,-5.9,52.05")]
    [InlineData("179.95,52,-179.95,52.05")]
    [InlineData("5.9,52,6.0001,52.05")]
    [InlineData("5.9,52,5.95,52.1001")]
    public async Task InvalidOrTooLargeBboxesAreRejected(string bbox)
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");
        Assert.Equal("INVALID_BBOX", Code(await GetJson(client, "/api/v1/assets?bbox=" + bbox, HttpStatusCode.BadRequest)));
        Assert.Equal("INVALID_BBOX", Code(await GetJson(client, "/api/v1/insights?bbox=" + bbox, HttpStatusCode.BadRequest)));
    }

    [Theory]
    [InlineData("3,50,3.1,50.1")]
    [InlineData("7.9,53.9,8,54")]
    [InlineData("5.85,51.95,5.95,52.05")]
    public async Task BboxBoundariesAreInclusive(string bbox)
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");
        var collection = await GetJson(client, "/api/v1/assets?bbox=" + bbox);
        Assert.Empty(collection.GetProperty("features").EnumerateArray());
        Assert.Equal(4, collection.GetProperty("metadata").GetProperty("filters").GetProperty("bbox").GetArrayLength());
        await GetJson(client, "/api/v1/insights?bbox=" + bbox);
    }

    [Fact]
    public async Task BboxSelectsIntersectingFullGeometriesAndOnlyDensityUsesAClippedCopy()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        var (claim, ids) = await PublishAsync(db, "liander-lv-sample", new[]
        {
            new FixtureAsset("long", Line(210600, 467900, 210750, 467900, 210900, 467900), Material: "Koper"),
            At("far", 214000, 470000)
        }, quarantine: new[] { "GEOMETRY_PATHS_MISSING" });
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");
        var bbox = BboxAround(210740, 467890, 210760, 467910);

        var collection = await GetJson(client, "/api/v1/assets?bbox=" + bbox);
        var feature = Assert.Single(collection.GetProperty("features").EnumerateArray());
        Assert.Equal(ids[0].ToString(), feature.GetProperty("id").GetString());
        Assert.Equal("intersects", collection.GetProperty("metadata").GetProperty("bboxMode").GetString());
        var path = feature.GetProperty("geometry").GetProperty("coordinates")[0];
        Assert.Equal(3, path.GetArrayLength());
        var expectedStart = RdToWgs84Transformer.ToWgs84(Rd.CreateMultiLineString(new[]
            { Rd.CreateLineString(Line(210600, 467900, 210900, 467900)) })).Coordinates[0];
        Assert.Equal(expectedStart.X, path[0][0].GetDouble(), 9);
        Assert.Equal(expectedStart.Y, path[0][1].GetDouble(), 9);
        var properties = feature.GetProperty("properties");
        Assert.Equal(claim.Job.JobId, properties.GetProperty("jobId").GetGuid());
        Assert.Equal("liander-lv-v1", properties.GetProperty("mappingVersion").GetString());
        Assert.Equal(JsonValueKind.Null, properties.GetProperty("voltageKv").ValueKind);

        var insights = await GetJson(client, "/api/v1/insights?bbox=" + bbox);
        var quality = Assert.Single(insights.GetProperty("importQuality").EnumerateArray());
        Assert.Equal(3, quality.GetProperty("read").GetInt64());
        Assert.Equal(2, quality.GetProperty("accepted").GetInt64());
        Assert.Equal(1, quality.GetProperty("quarantined").GetInt64());
        var selection = insights.GetProperty("selection");
        Assert.Equal(1, selection.GetProperty("assetCount").GetInt64());
        Assert.Equal(300, selection.GetProperty("fullGeometryLengthMeters").GetDouble(), 6);
        Assert.Contains("IMPORT_QUALITY_COVERS_FULL_IMPORT", insights.GetProperty("notes").EnumerateArray().Select(n => n.GetString()));
        var density = insights.GetProperty("density").GetProperty("combined");
        Assert.Equal(JsonValueKind.Null, density.GetProperty("nullReason").ValueKind);
        Assert.Equal("sourceSelectionWithinRequestBbox", density.GetProperty("area").GetProperty("kind").GetString());
        // De WGS84-bbox omsluit het RD-vierkant van 20 m; de geknipte lengte ligt daar dichtbij.
        Assert.InRange(density.GetProperty("clippedLengthMeters").GetDouble(), 19.5, 22);
        Assert.InRange(density.GetProperty("areaKm2").GetDouble(), 0.0004, 0.0005);

        var stored = (await db.Repository.GetResultAsync(claim.Job.JobId))!.Assets.Single(a => a.AssetId == ids[0]);
        Assert.Equal(new[] { 210600d, 210750d, 210900d }, stored.Geometry.Coordinates.Select(c => c.X));
        Assert.Equal(300, stored.Geometry.Length, 9);
    }

    [Fact]
    public async Task InsightsSeparateFullImportQualityFromFilteredSelectionMix()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await PublishAsync(db, "enexis-mv-sample", new[]
        {
            new FixtureAsset("1", Line(252510, 608260, 252610, 608260), 10, "GPLK"),
            new FixtureAsset("2", Line(252510, 608300, 252560, 608300), 10, null),
            new FixtureAsset("3", Line(252510, 608400, 252530, 608400), null, "XLPE")
        }, quarantine: new[] { "SOURCE_ID_DUPLICATE", "SOURCE_ID_DUPLICATE" },
            quality: new ImportQualityCounters(5, 1, 2, null));
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");

        var all = await GetJson(client, "/api/v1/insights");
        var quality = Assert.Single(all.GetProperty("importQuality").EnumerateArray());
        Assert.Equal(60, quality.GetProperty("acceptedPercent").GetDouble());
        Assert.Equal(40, quality.GetProperty("quarantinedPercent").GetDouble());
        var reason = Assert.Single(quality.GetProperty("quarantineReasons").EnumerateArray());
        Assert.Equal("SOURCE_ID_DUPLICATE", reason.GetProperty("reasonCode").GetString());
        Assert.Equal(2, reason.GetProperty("count").GetInt64());
        Assert.Equal(100, quality.GetProperty("sourceIdsPresentPercent").GetDouble());
        Assert.Equal(1, quality.GetProperty("extraDuplicateOccurrences").GetInt64());
        Assert.Equal(2, quality.GetProperty("duplicateRejectedRecords").GetInt64());
        Assert.Equal(JsonValueKind.Null, quality.GetProperty("geometriesUsable").ValueKind);
        Assert.Equal(JsonValueKind.Null, quality.GetProperty("geometriesUsablePercent").ValueKind);
        var qualityNotes = quality.GetProperty("notes").EnumerateArray()
            .Select(n => n.GetProperty("field").GetString() + ":" + n.GetProperty("code").GetString()).ToArray();
        Assert.Contains("geometriesUsable:NOT_MEASURED", qualityNotes);
        Assert.Equal(2, quality.GetProperty("knownVoltageKv").GetInt64());
        Assert.Equal(66.67, quality.GetProperty("knownVoltageKvPercent").GetDouble());
        Assert.Equal(66.67, quality.GetProperty("knownMaterialPercent").GetDouble());

        var selection = all.GetProperty("selection");
        Assert.Equal(3, selection.GetProperty("assetCount").GetInt64());
        var materials = selection.GetProperty("materials").EnumerateArray().ToArray();
        Assert.Equal(3, materials.Length);
        Assert.Equal(JsonValueKind.Null, materials[^1].GetProperty("value").ValueKind);
        Assert.Equal(33.33, materials[^1].GetProperty("percent").GetDouble());
        var kv = selection.GetProperty("voltageKv").EnumerateArray().ToArray();
        Assert.Equal(10, kv[0].GetProperty("voltageKv").GetDouble());
        Assert.Equal(2, kv[0].GetProperty("count").GetInt64());
        Assert.Equal(JsonValueKind.Null, kv[1].GetProperty("voltageKv").ValueKind);
        Assert.Equal("MV", Assert.Single(selection.GetProperty("voltageClasses").EnumerateArray()).GetProperty("value").GetString());
        Assert.DoesNotContain("SELECTIONS_NOT_COMPARABLE", all.GetProperty("notes").EnumerateArray().Select(n => n.GetString()));

        var filtered = await GetJson(client, "/api/v1/insights?material=GPLK");
        Assert.Equal(1, filtered.GetProperty("selection").GetProperty("assetCount").GetInt64());
        Assert.Equal(3, filtered.GetProperty("importQuality")[0].GetProperty("accepted").GetInt64());
        Assert.Contains(filtered.GetProperty("selection").GetProperty("notes").EnumerateArray(),
            n => n.GetProperty("code").GetString() == "MATERIAL_FILTER_EXCLUDES_UNKNOWN");
        var density = filtered.GetProperty("density").GetProperty("combined");
        Assert.Equal(100, density.GetProperty("clippedLengthMeters").GetDouble(), 6);
        Assert.Equal(0.04, density.GetProperty("areaKm2").GetDouble(), 6);
        Assert.Equal(2500, density.GetProperty("metersPerKm2").GetDouble(), 6);

        var assets = await GetJson(client, "/api/v1/assets?material=GPLK");
        Assert.Equal("GPLK", Assert.Single(assets.GetProperty("features").EnumerateArray())
            .GetProperty("properties").GetProperty("material").GetString());
        Assert.Empty((await GetJson(client, "/api/v1/assets?material=gplk")).GetProperty("features").EnumerateArray());
    }

    [Fact]
    public async Task ZeroDenominatorsAndUnmeasuredCountersStayNull()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await PublishAsync(db, "liander-lv-sample", Array.Empty<FixtureAsset>());
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");
        var insights = await GetJson(client, "/api/v1/insights?operator=Liander");
        var quality = Assert.Single(insights.GetProperty("importQuality").EnumerateArray());
        Assert.Equal(0, quality.GetProperty("read").GetInt64());
        foreach (var field in new[] { "acceptedPercent", "quarantinedPercent", "sourceIdsPresent",
                     "sourceIdsPresentPercent", "geometriesUsable", "knownVoltageKvPercent", "knownMaterialPercent" })
            Assert.Equal(JsonValueKind.Null, quality.GetProperty(field).ValueKind);
        var notes = quality.GetProperty("notes").EnumerateArray()
            .Select(n => n.GetProperty("field").GetString() + ":" + n.GetProperty("code").GetString()).ToArray();
        Assert.Contains("acceptedPercent:ZERO_DENOMINATOR", notes);
        Assert.Contains("sourceIdsPresent:NOT_MEASURED", notes);
        Assert.Contains("knownMaterialPercent:ZERO_DENOMINATOR", notes);
        Assert.Equal(0, quality.GetProperty("knownVoltageKv").GetInt64());
        Assert.Equal(0, insights.GetProperty("selection").GetProperty("assetCount").GetInt64());
        // Een geslaagde lege import in een gedefinieerd gebied: gemeten nul, niet onbekend.
        var density = insights.GetProperty("density").GetProperty("combined");
        Assert.Equal(0, density.GetProperty("clippedLengthMeters").GetDouble());
        Assert.Equal(0, density.GetProperty("metersPerKm2").GetDouble());
        Assert.Empty((await GetJson(client, "/api/v1/assets?operator=Liander")).GetProperty("features").EnumerateArray());
    }

    [Fact]
    public async Task AreaPublicationUsesItsChosenAreaAndOverlapWithTheSampleIsNoted()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        await PublishAsync(db, "liander-lv-sample", new[] { At("1", 210700, 467900) });
        // 1 km lijn binnen het testgebied (99500..100500 × 449000..451000) van 1 × 2 km.
        var (area, _) = await PublishAsync(db, "liander-lv-gebied",
            new[] { new FixtureAsset("2", Line(99500, 450000, 100500, 450000)) });
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");

        var all = await GetJson(client, "/api/v1/insights?operator=Liander");
        Assert.Equal(2, all.GetProperty("snapshots").GetArrayLength());
        Assert.Contains("SELECTIONS_MAY_OVERLAP", all.GetProperty("notes").EnumerateArray().Select(n => n.GetString()));
        var density = all.GetProperty("density").GetProperty("bySource").EnumerateArray()
            .Single(d => d.GetProperty("sourceProfile").GetString() == "liander-lv-gebied");
        Assert.Equal(new[] { 99500d, 449000, 100500, 451000 },
            density.GetProperty("area").GetProperty("sourceBbox").EnumerateArray().Select(v => v.GetDouble()));
        Assert.Equal(2, density.GetProperty("areaKm2").GetDouble(), 6);
        Assert.Equal(500, density.GetProperty("metersPerKm2").GetDouble(), 3);

        var only = await GetJson(client, "/api/v1/insights?jobId=" + area.Job.JobId);
        Assert.DoesNotContain("SELECTIONS_MAY_OVERLAP", only.GetProperty("notes").EnumerateArray().Select(n => n.GetString()));
    }

    [Fact]
    public async Task DensityNeedsOneExplicitAreaAndNeverComparesDifferentSources()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        var (liander, lianderIds) = await PublishAsync(db, "liander-lv-sample",
            new[] { new FixtureAsset("1", Line(210600, 467900, 210900, 467900)) });
        await PublishAsync(db, "stedin-mv-sample", new[] { At("1:239753", 90000, 440000) });
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");

        var all = await GetJson(client, "/api/v1/insights");
        Assert.Equal("MULTIPLE_SOURCE_AREAS", all.GetProperty("density").GetProperty("combined").GetProperty("nullReason").GetString());
        Assert.Contains("SELECTIONS_NOT_COMPARABLE", all.GetProperty("notes").EnumerateArray().Select(n => n.GetString()));
        var bySource = all.GetProperty("density").GetProperty("bySource").EnumerateArray()
            .ToDictionary(d => d.GetProperty("sourceProfile").GetString()!);
        Assert.Equal("NO_ANALYSIS_AREA", bySource["stedin-mv-sample"].GetProperty("nullReason").GetString());
        Assert.Equal(JsonValueKind.Null, bySource["stedin-mv-sample"].GetProperty("area").ValueKind);
        Assert.Equal(5000, bySource["liander-lv-sample"].GetProperty("metersPerKm2").GetDouble(), 6);

        foreach (var query in new[] { "operator=Liander", "voltageClass=lv" })
        {
            var single = (await GetJson(client, "/api/v1/insights?" + query)).GetProperty("density").GetProperty("combined");
            Assert.Equal(200, single.GetProperty("clippedLengthMeters").GetDouble(), 6);
            Assert.Equal(0.04, single.GetProperty("areaKm2").GetDouble(), 9);
            Assert.Equal(5000, single.GetProperty("metersPerKm2").GetDouble(), 6);
            var area = single.GetProperty("area");
            Assert.Equal("sourceSelection", area.GetProperty("kind").GetString());
            Assert.Equal("EPSG:28992", area.GetProperty("crs").GetString());
            Assert.Equal(new[] { 210650d, 467800, 210850, 468000 },
                area.GetProperty("sourceBbox").EnumerateArray().Select(v => v.GetDouble()));
        }
        var stedin = await GetJson(client, "/api/v1/insights?operator=Stedin");
        Assert.Equal("NO_ANALYSIS_AREA", stedin.GetProperty("density").GetProperty("combined").GetProperty("nullReason").GetString());
        Assert.Equal(1, stedin.GetProperty("selection").GetProperty("assetCount").GetInt64());

        var elsewhere = BboxAround(252500, 608250, 252700, 608450);
        var outside = (await GetJson(client, "/api/v1/insights?operator=Liander&bbox=" + elsewhere))
            .GetProperty("density").GetProperty("combined");
        Assert.Equal("AREA_OUTSIDE_SOURCE_SELECTION", outside.GetProperty("nullReason").GetString());
        Assert.Equal(JsonValueKind.Null, outside.GetProperty("metersPerKm2").ValueKind);

        var stored = (await db.Repository.GetResultAsync(liander.Job.JobId))!.Assets.Single();
        Assert.Equal(lianderIds[0], stored.AssetId);
        Assert.Equal(300, stored.Geometry.Length, 9);
        var exported = await GetJson(client, "/api/v1/jobs/" + liander.Job.JobId + "/exports/assets");
        Assert.Equal(2, exported.GetProperty("features")[0].GetProperty("geometry").GetProperty("coordinates")[0].GetArrayLength());
    }

    [Fact]
    public async Task JobIdSelectsOneHistoricalSucceededSnapshot()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        var (old, oldIds) = await PublishAsync(db, "liander-lv-sample", new[] { At("old", 210700, 467900) });
        var (current, _) = await PublishAsync(db, "liander-lv-sample", new[] { At("current", 210700, 467900) });
        var failed = await db.ClaimAsync(at: db.Clock.GetUtcNow());
        await db.Repository.FailAsync(failed, "SOURCE_HTTP_ERROR", db.Clock.GetUtcNow());
        var queued = await db.SubmitAsync(at: db.Clock.GetUtcNow());
        await using var app = new ApiFixture(db);
        using var client = await app.ClientAsync("Analyst");

        var history = await GetJson(client, "/api/v1/assets?jobId=" + old.Job.JobId);
        Assert.Equal(oldIds[0].ToString(), Assert.Single(history.GetProperty("features").EnumerateArray()).GetProperty("id").GetString());
        var snapshot = Assert.Single(history.GetProperty("metadata").GetProperty("snapshots").EnumerateArray());
        Assert.Equal(old.Job.JobId, snapshot.GetProperty("jobId").GetGuid());
        Assert.False(snapshot.GetProperty("current").GetBoolean());
        var latest = Assert.Single((await GetJson(client, "/api/v1/assets")).GetProperty("metadata").GetProperty("snapshots").EnumerateArray());
        Assert.Equal(current.Job.JobId, latest.GetProperty("jobId").GetGuid());
        Assert.True(latest.GetProperty("current").GetBoolean());

        var insights = await GetJson(client, "/api/v1/insights?jobId=" + old.Job.JobId);
        Assert.Equal(old.Job.JobId, Assert.Single(insights.GetProperty("importQuality").EnumerateArray()).GetProperty("jobId").GetGuid());
        Assert.Empty((await GetJson(client, "/api/v1/assets?operator=Enexis&jobId=" + old.Job.JobId)).GetProperty("features").EnumerateArray());

        foreach (var id in new[] { failed.Job.JobId, queued.Job.JobId })
        {
            Assert.Equal("RESULT_NOT_AVAILABLE", Code(await GetJson(client, "/api/v1/assets?jobId=" + id, HttpStatusCode.Conflict)));
            Assert.Equal("RESULT_NOT_AVAILABLE", Code(await GetJson(client, "/api/v1/insights?jobId=" + id, HttpStatusCode.Conflict)));
        }
        Assert.Equal("JOB_NOT_FOUND", Code(await GetJson(client, "/api/v1/assets?jobId=" + Guid.NewGuid(), HttpStatusCode.NotFound)));
    }

    [Fact]
    public void Wgs84BboxMapsBackToTheOriginalRdCorners()
    {
        var corners = RdToWgs84Transformer.ToWgs84(Rd.CreateMultiLineString(new[]
            { Rd.CreateLineString(Line(210650, 467800, 210850, 468000)) })).Coordinates;
        var polygon = RdToWgs84Transformer.Wgs84BoxToRd(corners[0].X, corners[0].Y, corners[1].X, corners[1].Y);
        Assert.Equal(28992, polygon.SRID);
        Assert.True(polygon.IsValid);
        var ring = polygon.ExteriorRing.Coordinates;
        Assert.Equal(16 * 4 + 1, ring.Length);
        // Gemeten rondreisafwijking ca. 1,2 cm: de omgekeerde Helmert-stap is een benadering.
        Assert.True(ring[0].Distance(new Coordinate(210650, 467800)) < 0.05);
        Assert.True(ring[32].Distance(new Coordinate(210850, 468000)) < 0.05);
        Assert.Throws<ArgumentException>(() => RdToWgs84Transformer.Wgs84BoxToRd(5, 52, 5, 52.1));
        Assert.Throws<ArgumentException>(() => RdToWgs84Transformer.Wgs84BoxToRd(5, 52, double.NaN, 52.1));
    }
}

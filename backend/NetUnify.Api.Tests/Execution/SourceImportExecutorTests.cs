using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Features;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO.Esri;
using NetUnify.Api.Connectors;
using NetUnify.Api.Execution;
using NetUnify.Api.Mapping;
using NetUnify.Api.Models;
using NetUnify.Api.Persistence;
using NetUnify.Api.Services;
using NetUnify.Api.Tests.Persistence;

namespace NetUnify.Api.Tests.Execution;

public sealed class SourceImportExecutorTests
{
    private const string Feature = """
        {"attributes":{"OBJECTID":7,"nominalvoltage":10000,"nominalvoltageuom":"V"},
         "geometry":{"paths":[[[210650,467800],[210660,467810]]]}}
        """;
    private static string Response(string features) =>
        """{"spatialReference":{"wkid":28992},"geometryType":"esriGeometryPolyline","features":"""
        + features + "}";

    [Theory]
    [InlineData("liander-lv-sample", "LV", 1)]
    [InlineData("enexis-mv-sample", "MV", 1)]
    [InlineData("stedin-mv-sample", "MV", 3)]
    public async Task RealConnectorsAndProcessorsPublishTheirProfile(string profile, string voltage, int count)
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var shape = new ShapeFixture();
        using var harness = new SourceHarness(fixture.Clock, shape.Path, Response("[" + Feature + "]"));
        var claim = await fixture.ClaimAsync(profile);
        await WorkerFixture.Runner(fixture, harness.Executor).RunAsync(claim, CancellationToken.None);
        var stored = (await fixture.Repository.GetJobAsync(claim.Job.JobId))!;
        Assert.Equal(ImportJobStatus.Succeeded, stored.Status);
        var result = (await fixture.Repository.GetResultAsync(claim.Job.JobId))!;
        Assert.Equal(count, result.Read);
        Assert.Equal(count, result.Assets.Count);
        Assert.All(result.Assets, a =>
        {
            Assert.Equal(stored.JobId, a.JobId);
            Assert.Equal(stored.Operator, a.Operator);
            Assert.Equal(voltage, a.VoltageClass);
            Assert.Equal(28992, a.Geometry.SRID);
        });
        var snapshot = Assert.Single(await fixture.Repository.GetPublishedSnapshotsAsync());
        Assert.Null(snapshot.SourceDate);
        Assert.Equal(count, snapshot.Quality!.SourceIdsPresent);
        Assert.Null(snapshot.Quality.GeometriesUsable);
        if (profile == "stedin-mv-sample")
        {
            var hash = await new StedinConnector().GetSnapshotIdAsync(shape.Path);
            Assert.Equal(stored.Dataset + "/" + hash, snapshot.SourceDataset);
            Assert.Equal(new[] { "1:demo", "2:demo", "3:demo" }, result.Assets.Select(a => a.SourceRecordId));
            // All temporary read locks have been released.
            using var writable = File.Open(shape.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        else
        {
            var uri = Assert.Single(harness.Requests);
            Assert.Contains("resultRecordCount=100", uri);
            Assert.Contains(profile == "liander-lv-sample" ? "210650" : "252500", uri);
        }
    }

    [Theory]
    [InlineData("liander-lv-sample")]
    [InlineData("enexis-mv-sample")]
    public async Task EmptySourceIsSuccessfulAndDuplicateQualityIsMeasured(string profile)
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var harness = new SourceHarness(fixture.Clock, null, Response("[]"));
        var empty = await fixture.ClaimAsync(profile);
        var output = await harness.Executor.ExecuteAsync(empty.Job);
        Assert.Equal(0, output.Result.Read);
        Assert.Equal(0, output.Metadata.Quality!.SourceIdsPresent);
        harness.Body = Response("[" + Feature + "," + Feature + ",{\"attributes\":{}}]");
        var duplicate = await harness.Executor.ExecuteAsync(empty.Job);
        Assert.Equal(3, duplicate.Result.Read);
        Assert.Empty(duplicate.Result.Assets);
        Assert.Equal(2, duplicate.Metadata.Quality!.SourceIdsPresent);
        Assert.Equal(1, duplicate.Metadata.Quality.ExtraDuplicateOccurrences);
        Assert.Equal(2, duplicate.Metadata.Quality.DuplicateRejectedRecords);
        Assert.Null(duplicate.Metadata.Quality.GeometriesUsable);
    }

    [Theory]
    [InlineData(".shp")]
    [InlineData(".shx")]
    [InlineData(".dbf")]
    [InlineData(".prj")]
    [InlineData(".cpg")]
    public async Task MissingStedinComponentFailsSafelyAndReleasesOtherLocks(string extension)
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var shape = new ShapeFixture();
        File.Delete(System.IO.Path.ChangeExtension(shape.Path, extension));
        using var harness = new SourceHarness(fixture.Clock, shape.Path, Response("[]"));
        var claim = await fixture.ClaimAsync("stedin-mv-sample");
        var error = await Assert.ThrowsAsync<ImportExecutionException>(() => harness.Executor.ExecuteAsync(claim.Job));
        Assert.Equal("SOURCE_FILES_MISSING", error.Code);
        var remaining = Directory.GetFiles(System.IO.Path.GetDirectoryName(shape.Path)!);
        foreach (var file in remaining)
        {
            using var writable = File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
    }

    [Theory]
    [InlineData("liander-lv-sample")]
    [InlineData("enexis-mv-sample")]
    public async Task HttpFailureIsNotAnEmptySuccess(string profile)
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var harness = new SourceHarness(fixture.Clock, null, "private stacktrace");
        harness.Status = HttpStatusCode.ServiceUnavailable;
        var claim = await fixture.ClaimAsync(profile);
        var error = await Assert.ThrowsAsync<ImportExecutionException>(() => harness.Executor.ExecuteAsync(claim.Job));
        Assert.Equal("SOURCE_HTTP_ERROR", error.Code);
        Assert.DoesNotContain("private", error.Message);
    }

    [Theory]
    [InlineData("liander-lv-sample", "not-json")]
    [InlineData("enexis-mv-sample", "not-json")]
    [InlineData("liander-lv-sample", "{}")]
    [InlineData("enexis-mv-sample", "{}")]
    [InlineData("liander-lv-sample", "{\"exceededTransferLimit\":true}")]
    [InlineData("enexis-mv-sample", "{\"exceededTransferLimit\":true}")]
    public async Task BadSourceResponsesHaveSafeFailureCode(string profile, string body)
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var harness = new SourceHarness(fixture.Clock, null, body);
        var claim = await fixture.ClaimAsync(profile);
        Assert.Equal("SOURCE_INVALID_RESPONSE",
            (await Assert.ThrowsAsync<ImportExecutionException>(() => harness.Executor.ExecuteAsync(claim.Job))).Code);
    }

    [Fact]
    public async Task ResponseOverRecordLimitIsRejectedBeforeMapping()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var harness = new SourceHarness(fixture.Clock, null,
            Response("[" + string.Join(",", Enumerable.Repeat(Feature, 101)) + "]"));
        var claim = await fixture.ClaimAsync();
        Assert.Equal("SOURCE_INVALID_RESPONSE",
            (await Assert.ThrowsAsync<ImportExecutionException>(() => harness.Executor.ExecuteAsync(claim.Job))).Code);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SourceTimeoutAndCallerCancellationAreDistinguished(bool callerCancellation)
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var harness = new SourceHarness(fixture.Clock, null, Response("[]"));
        harness.Options.SourceHttpTimeoutSeconds = .08;
        var started = WorkerFixture.Started();
        harness.OnRequest = async token =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
        };
        var claim = await fixture.ClaimAsync();
        using var cancellation = new CancellationTokenSource();
        var task = harness.Executor.ExecuteAsync(claim.Job, cancellation.Token);
        await started.Task;
        if (callerCancellation)
        {
            await cancellation.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        }
        else Assert.Equal("SOURCE_HTTP_ERROR", (await Assert.ThrowsAsync<ImportExecutionException>(() => task)).Code);
    }

    [Theory]
    [InlineData("mapping")]
    [InlineData("dataset")]
    [InlineData("selection")]
    public async Task IncompatibleStoredProfileDoesNotCallSource(string field)
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var harness = new SourceHarness(fixture.Clock, null, Response("[]"));
        var claim = await fixture.ClaimAsync();
        var job = field switch
        {
            "mapping" => claim.Job with { MappingVersion = "retired" },
            "dataset" => claim.Job with { Dataset = "other" },
            _ => claim.Job with { SelectionJson = "{}" }
        };
        var error = await Assert.ThrowsAsync<ImportExecutionException>(() => harness.Executor.ExecuteAsync(job));
        Assert.Equal(field == "mapping" ? "MAPPING_VERSION_UNSUPPORTED" : "SOURCE_UNAVAILABLE", error.Code);
        Assert.Empty(harness.Requests);
    }

    [Fact]
    public async Task UnclaimedAndCancelledExecutionDoesNotCallSource()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var harness = new SourceHarness(fixture.Clock, null, Response("[]"));
        var queued = await fixture.SubmitAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Executor.ExecuteAsync(queued.Job));
        var claim = (await fixture.Repository.TryClaimAsync(queued.Job.JobId, "source-test", fixture.Clock.GetUtcNow()))!;
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => harness.Executor.ExecuteAsync(claim.Job, cancelled.Token));
        Assert.Empty(harness.Requests);
    }

    [Fact]
    public async Task InvalidStedinEncodingAndWriteLockFailSafely()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var shape = new ShapeFixture();
        using var harness = new SourceHarness(fixture.Clock, shape.Path, Response("[]"));
        var claim = await fixture.ClaimAsync("stedin-mv-sample");
        File.WriteAllText(System.IO.Path.ChangeExtension(shape.Path, ".cpg"), "CP1252");
        Assert.Equal("SOURCE_INVALID_RESPONSE",
            (await Assert.ThrowsAsync<ImportExecutionException>(() => harness.Executor.ExecuteAsync(claim.Job))).Code);
        File.WriteAllText(System.IO.Path.ChangeExtension(shape.Path, ".cpg"), "UTF-8");
        using (var locked = File.Open(shape.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.Equal("SOURCE_INVALID_RESPONSE",
                (await Assert.ThrowsAsync<ImportExecutionException>(() => harness.Executor.ExecuteAsync(claim.Job))).Code);
        Assert.Equal(3, (await harness.Executor.ExecuteAsync(claim.Job)).Result.Read);
    }

    [Fact]
    public void ProcessorsAndGeometryMappersHonorCancelledToken()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using var json = JsonDocument.Parse("[]");
        var id = Guid.NewGuid();
        Assert.ThrowsAny<OperationCanceledException>(() => LianderImportProcessor.Process(json.RootElement, id, cancellation.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => EnexisImportProcessor.Process(json.RootElement, id, cancellation.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => StedinImportProcessor.Process(
            Array.Empty<(int, IFeature)>(), new string('a', 64), id, cancellation.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => ArcGisGeometryMapper.Map(default, cancellation.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => StedinGeometryMapper.Map(null, cancellation.Token));
    }

    [Fact]
    public void RegisteredWorkerCanBeDisabledAndHttpTimeoutsAreConfigured()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Worker:Enabled"] = "false", ["Worker:SourceHttpTimeoutSeconds"] = "12"
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new JobStorageOptions { ConnectionString = "Data Source=:memory:" });
        services.AddImportExecution(config, System.IO.Path.GetTempPath());
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        _ = provider.GetRequiredService<ImportExecutionRegistration.WorkerConfigurationChecked>();
        Assert.Empty(provider.GetServices<Microsoft.Extensions.Hosting.IHostedService>());
        Assert.Equal(12, provider.GetRequiredService<ImportWorkerOptions>().SourceHttpTimeoutSeconds);
        using var client = provider.GetRequiredService<IHttpClientFactory>()
            .CreateClient(nameof(LianderConnector));
        Assert.Equal(TimeSpan.FromSeconds(12), client.Timeout);
    }

    [Theory]
    [InlineData("AttemptTimeoutSeconds", "NaN")]
    [InlineData("SourceHttpTimeoutSeconds", "0")]
    [InlineData("HeartbeatSeconds", "45")]
    [InlineData("CancellationPollSeconds", "6")]
    [InlineData("RecoverySeconds", "-1")]
    public void InvalidTimingConfigurationIsRejected(string key, string value)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Worker:" + key] = value
        }).Build();
        var services = new ServiceCollection();
        services.AddSingleton(new JobStorageOptions());
        services.AddImportExecution(config, System.IO.Path.GetTempPath());
        using var provider = services.BuildServiceProvider();
        Assert.Throws<InvalidOperationException>(() =>
            provider.GetRequiredService<ImportExecutionRegistration.WorkerConfigurationChecked>());
    }

    // ---- Gebiedsprofielen (vrij gekozen RD-gebied, telling en paginering) ----

    private static string AreaFeature(int objectId) =>
        "{\"attributes\":{\"OBJECTID\":" + objectId
        + ",\"nominalvoltage\":10000,\"nominalvoltageuom\":\"V\"},\"geometry\":{\"paths\":[[[100000,450000],[100010,450010]]]}}";

    /// <summary>ArcGIS-gedrag: telling, daarna pagina's per resultOffset met exceededTransferLimit zolang er meer is.</summary>
    private static Func<string, string> PagedSource(int total, int? pageOverride = null) => uri =>
    {
        if (uri.Contains("returnCountOnly=true")) return "{\"count\":" + total + "}";
        var offset = int.Parse(System.Text.RegularExpressions.Regex.Match(uri, "resultOffset=(\\d+)").Groups[1].Value);
        var size = pageOverride ?? Math.Max(0, Math.Min(1000, total - offset));
        var features = Enumerable.Range(offset + 1, size).Select(AreaFeature);
        var more = offset + size < total;
        return "{\"spatialReference\":{\"wkid\":28992},\"geometryType\":\"esriGeometryPolyline\",\"exceededTransferLimit\":"
            + (more ? "true" : "false") + ",\"features\":[" + string.Join(",", features) + "]}";
    };

    [Theory]
    [InlineData("liander-lv-gebied", "LV")]
    [InlineData("enexis-mv-gebied", "MV")]
    public async Task AreaProfilesCountThenPageAndPublishAllRecords(string profile, string voltage)
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var harness = new SourceHarness(fixture.Clock, null, "{}") { Responder = PagedSource(2300) };
        var claim = await fixture.ClaimAsync(profile);
        await WorkerFixture.Runner(fixture, harness.Executor).RunAsync(claim, CancellationToken.None);
        var stored = (await fixture.Repository.GetJobAsync(claim.Job.JobId))!;
        Assert.Equal(ImportJobStatus.Succeeded, stored.Status);
        Assert.Equal(PersistenceFixture.TestArea.ToSelectionJson(), stored.SelectionJson);
        var result = (await fixture.Repository.GetResultAsync(claim.Job.JobId))!;
        Assert.Equal(2300, result.Read);
        Assert.Equal(2300, result.Assets.Count);
        Assert.All(result.Assets, a => Assert.Equal(voltage, a.VoltageClass));
        Assert.Equal(4, harness.Requests.Count);
        Assert.Contains("returnCountOnly=true", harness.Requests[0]);
        Assert.All(harness.Requests, uri => Assert.Contains("geometry=99500%2C449000%2C100500%2C451000", uri));
        Assert.Equal(new[] { "0", "1000", "2000" }, harness.Requests.Skip(1)
            .Select(uri => System.Text.RegularExpressions.Regex.Match(uri, "resultOffset=(\\d+)").Groups[1].Value));
        Assert.All(harness.Requests.Skip(1), uri => Assert.Contains("resultRecordCount=1000", uri));
        var snapshot = Assert.Single(await fixture.Repository.GetPublishedSnapshotsAsync());
        Assert.Equal(profile, snapshot.SourceProfile);
    }

    [Theory]
    [InlineData("liander-lv-gebied")]
    [InlineData("enexis-mv-gebied")]
    public async Task AreaOverTheRecordLimitFailsAfterTheCountWithoutFetchingFeatures(string profile)
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var harness = new SourceHarness(fixture.Clock, null, "{}") { Responder = PagedSource(5001) };
        var claim = await fixture.ClaimAsync(profile);
        var error = await Assert.ThrowsAsync<ImportExecutionException>(() => harness.Executor.ExecuteAsync(claim.Job));
        Assert.Equal("SELECTION_TOO_LARGE", error.Code);
        Assert.Contains("returnCountOnly=true", Assert.Single(harness.Requests));
    }

    [Fact]
    public async Task AreaPagesBeyondTheCountedLimitStillFailInsteadOfTruncating()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        // De telling zegt 10, maar de bron blijft volle pagina's met "meer" leveren.
        using var harness = new SourceHarness(fixture.Clock, null, "{}")
        {
            Responder = uri => uri.Contains("returnCountOnly=true") ? "{\"count\":10}" : PagedSource(100000)(uri)
        };
        var claim = await fixture.ClaimAsync("liander-lv-gebied");
        var error = await Assert.ThrowsAsync<ImportExecutionException>(() => harness.Executor.ExecuteAsync(claim.Job));
        Assert.Equal("SELECTION_TOO_LARGE", error.Code);
        Assert.Equal(7, harness.Requests.Count); // telling + 6 pagina's: bij 6000 > 5000 stopt het
    }

    [Theory]
    [InlineData("{\"error\":{\"code\":400}}")]
    [InlineData("{\"count\":\"veel\"}")]
    [InlineData("{\"count\":-1}")]
    [InlineData("[]")]
    public async Task InvalidAreaCountIsAnInvalidResponse(string count)
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var harness = new SourceHarness(fixture.Clock, null, "{}")
        {
            Responder = uri => uri.Contains("returnCountOnly=true") ? count : PagedSource(1)(uri)
        };
        var claim = await fixture.ClaimAsync("enexis-mv-gebied");
        var error = await Assert.ThrowsAsync<ImportExecutionException>(() => harness.Executor.ExecuteAsync(claim.Job));
        Assert.Equal("SOURCE_INVALID_RESPONSE", error.Code);
        Assert.Single(harness.Requests);
    }

    [Theory]
    [InlineData("liander-lv-gebied", "\"yes\"")]
    [InlineData("enexis-mv-gebied", "\"yes\"")]
    [InlineData("liander-lv-gebied", "1")]
    public async Task InvalidTransferFlagOnAPageIsAnInvalidResponse(string profile, string flag)
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var harness = new SourceHarness(fixture.Clock, null, "{}")
        {
            Responder = uri => uri.Contains("returnCountOnly=true") ? "{\"count\":1}"
                : PagedSource(1)(uri).Replace("\"exceededTransferLimit\":false", "\"exceededTransferLimit\":" + flag)
        };
        var claim = await fixture.ClaimAsync(profile);
        var error = await Assert.ThrowsAsync<ImportExecutionException>(() => harness.Executor.ExecuteAsync(claim.Job));
        Assert.Equal("SOURCE_INVALID_RESPONSE", error.Code);
    }

    [Fact]
    public async Task AreaPageWithWrongCrsIsAnInvalidResponse()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var harness = new SourceHarness(fixture.Clock, null, "{}")
        {
            Responder = uri => uri.Contains("returnCountOnly=true") ? "{\"count\":1}"
                : PagedSource(1)(uri).Replace("\"wkid\":28992", "\"wkid\":4326")
        };
        var claim = await fixture.ClaimAsync("liander-lv-gebied");
        Assert.Equal("SOURCE_INVALID_RESPONSE",
            (await Assert.ThrowsAsync<ImportExecutionException>(() => harness.Executor.ExecuteAsync(claim.Job))).Code);
    }

    [Fact]
    public async Task AreaTimeoutAppliesPerRequestAndIsASourceError()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var harness = new SourceHarness(fixture.Clock, null, "{}") { Responder = PagedSource(1500) };
        harness.Options.SourceHttpTimeoutSeconds = .08;
        harness.OnRequest = async token =>
        {
            // De telling en de eerste pagina antwoorden; de tweede pagina blijft hangen.
            if (harness.Requests.Count == 3) await Task.Delay(Timeout.Infinite, token);
        };
        var claim = await fixture.ClaimAsync("enexis-mv-gebied");
        var error = await Assert.ThrowsAsync<ImportExecutionException>(() => harness.Executor.ExecuteAsync(claim.Job));
        Assert.Equal("SOURCE_HTTP_ERROR", error.Code);
        Assert.Equal(3, harness.Requests.Count);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"kind\":\"bbox\",\"crs\":\"EPSG:28992\",\"bbox\":[99500,449000,110500,461000]}")]
    [InlineData("{\"kind\":\"bbox\",\"crs\":\"EPSG:28992\",\"bbox\":[99500, 449000, 100500, 451000]}")]
    [InlineData("{\"kind\":\"area\",\"crs\":\"EPSG:28992\",\"maxAreaKm2\":25,\"maxRecords\":5000}")]
    public async Task AreaJobWithInvalidStoredSelectionDoesNotCallSource(string selection)
    {
        using var shape = new ShapeFixture();
        foreach (var profile in new[] { "liander-lv-gebied", "stedin-mv-gebied" })
        {
            await using var fixture = await PersistenceFixture.CreateAsync();
            using var harness = new SourceHarness(fixture.Clock, shape.Path, "{}");
            var claim = await fixture.ClaimAsync(profile);
            var error = await Assert.ThrowsAsync<ImportExecutionException>(
                () => harness.Executor.ExecuteAsync(claim.Job with { SelectionJson = selection }));
            Assert.Equal("SOURCE_UNAVAILABLE", error.Code);
            Assert.Empty(harness.Requests);
        }
    }

    [Fact]
    public async Task StedinAreaReadsMatchingActiveRecordsWithTheirRealRecordNumbers()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var shape = new ShapeFixture();
        using var harness = new SourceHarness(fixture.Clock, shape.Path, "{}");
        // Raakt alleen de lijnen van records 3 en 4 (x 100002/100003 .. 100052/100053) bij hun oostelijke eind.
        var area = RdArea.Create(100052, 450080, 100100, 450200);
        var claim = await fixture.ClaimAsync("stedin-mv-gebied", area: area);
        await WorkerFixture.Runner(fixture, harness.Executor).RunAsync(claim, CancellationToken.None);
        var stored = (await fixture.Repository.GetJobAsync(claim.Job.JobId))!;
        Assert.Equal(ImportJobStatus.Succeeded, stored.Status);
        var result = (await fixture.Repository.GetResultAsync(claim.Job.JobId))!;
        Assert.Equal(new[] { "3:demo", "4:demo" }, result.Assets.Select(a => a.SourceRecordId));
        var snapshot = Assert.Single(await fixture.Repository.GetPublishedSnapshotsAsync());
        Assert.Equal(stored.Dataset + "/" + await new StedinConnector().GetSnapshotIdAsync(shape.Path), snapshot.SourceDataset);
        Assert.Empty(harness.Requests);
        using var writable = File.Open(shape.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [Fact]
    public async Task StedinAreaWithoutMatchesIsAnEmptySuccessAndOverTheLimitIsRefused()
    {
        await using var fixture = await PersistenceFixture.CreateAsync();
        using var shape = new ShapeFixture();
        using var harness = new SourceHarness(fixture.Clock, shape.Path, "{}");
        var empty = await fixture.ClaimAsync("stedin-mv-gebied", area: RdArea.Create(120000, 450000, 121000, 451000));
        var output = await harness.Executor.ExecuteAsync(empty.Job);
        Assert.Equal(0, output.Result.Read);
        Assert.Throws<SourceSelectionTooLargeException>(() =>
            new StedinConnector().ReadArea(shape.Path, PersistenceFixture.TestArea, 3));
        Assert.Equal(4, new StedinConnector().ReadArea(shape.Path, PersistenceFixture.TestArea, 4).Count);
    }

    private sealed class SourceHarness : IDisposable
    {
        private readonly HttpClient _liander;
        private readonly HttpClient _enexis;
        public List<string> Requests { get; } = new();
        public string Body { get; set; }
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public Func<CancellationToken, Task>? OnRequest { get; set; }
        /// <summary>Optioneel antwoord per URL (voor telling en pagina's); anders geldt Body.</summary>
        public Func<string, string>? Responder { get; set; }
        public ImportWorkerOptions Options { get; } = WorkerFixture.Options();
        public SourceImportExecutor Executor { get; }

        public SourceHarness(TimeProvider clock, string? shapePath, string body)
        {
            Body = body;
            Options.StedinShapefilePath = shapePath;
            _liander = new HttpClient(new Handler(this));
            _enexis = new HttpClient(new Handler(this));
            Executor = new(new LianderConnector(_liander), new EnexisConnector(_enexis),
                new StedinConnector(), Options, clock);
        }
        public void Dispose() { _liander.Dispose(); _enexis.Dispose(); }
        private sealed class Handler(SourceHarness owner) : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                var uri = request.RequestUri!.ToString();
                owner.Requests.Add(uri);
                if (owner.OnRequest is not null) await owner.OnRequest(token);
                var body = owner.Responder?.Invoke(uri) ?? owner.Body;
                return new(owner.Status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            }
        }
    }

    private sealed class ShapeFixture : IDisposable
    {
        private readonly string _directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "NetUnify.Worker.Tests", Guid.NewGuid().ToString("N"));
        public string Path => System.IO.Path.Combine(_directory, "Middenspanningsverbindingen.shp");
        public ShapeFixture()
        {
            Directory.CreateDirectory(_directory);
            var factory = new GeometryFactory(new PrecisionModel(), 28992);
            var features = Enumerable.Range(0, 4).Select(index => new Feature(
                factory.CreateMultiLineString(new[] { factory.CreateLineString(new[]
                {
                    new Coordinate(100000 + index, 450000), new Coordinate(100050 + index, 450100)
                }) }), new AttributesTable { { "Id", "demo" } })).ToArray();
            const string rd = """
                PROJCS["RD_New",GEOGCS["GCS_Amersfoort",DATUM["D_Amersfoort",
                SPHEROID["Bessel_1841",6377397.155,299.1528128]],PRIMEM["Greenwich",0.0],
                UNIT["Degree",0.0174532925199433]],PROJECTION["Double_Stereographic"],
                PARAMETER["False_Easting",155000.0],PARAMETER["False_Northing",463000.0],
                PARAMETER["Central_Meridian",5.38763888888889],PARAMETER["Scale_Factor",0.9999079],
                PARAMETER["Latitude_Of_Origin",52.15616055555555],UNIT["Meter",1.0]]
                """;
            Shapefile.WriteAllFeatures(features, Path, projection: rd, encoding: Encoding.UTF8);
            File.WriteAllText(System.IO.Path.ChangeExtension(Path, ".cpg"), "UTF-8");
        }
        public void Dispose()
        {
            var root = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "NetUnify.Worker.Tests"))
                + System.IO.Path.DirectorySeparatorChar;
            if (!System.IO.Path.GetFullPath(_directory).StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Unexpected test cleanup directory.");
            foreach (var file in Directory.GetFiles(_directory)) File.Delete(file);
            Directory.Delete(_directory);
        }
    }
}

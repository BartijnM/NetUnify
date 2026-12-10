using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using NetUnify.Api.Http;
using NetUnify.Api.Tests.Persistence;

namespace NetUnify.Api.Tests.Http;

/// <summary>
/// De gebouwde frontend op dezelfde origin als de API. Een tijdelijke dist-map met een vaste index.html
/// en asset vervangt de echte Vite-build; de API-routes blijven hun eigen antwoorden geven.
/// </summary>
public sealed class FrontendHostingTests : IAsyncLifetime
{
    private const string IndexHtml = "<!doctype html><title>NetUnify-test</title><div id=\"root\"></div>";
    private readonly string _dist = Path.Combine(Path.GetTempPath(), "NetUnify.Frontend.Tests", Guid.NewGuid().ToString("N"));
    private PersistenceFixture _db = null!;
    private ApiFixture _app = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(Path.Combine(_dist, "assets"));
        Directory.CreateDirectory(Path.Combine(_dist, "arcgis-assets"));
        await File.WriteAllTextAsync(Path.Combine(_dist, "index.html"), IndexHtml);
        await File.WriteAllTextAsync(Path.Combine(_dist, "assets", "index-abc123.js"), "console.log('app');");
        await File.WriteAllTextAsync(Path.Combine(_dist, "arcgis-assets", "worker.js"), "self.onmessage=null;");
        await File.WriteAllTextAsync(Path.Combine(_dist, "notes.unknownext"), "geen bekend type");
        _db = await PersistenceFixture.CreateAsync();
        _app = new ApiFixture(_db, testAuth: false, environment: "Production",
            settings: new Dictionary<string, string?> { ["Frontend:DistPath"] = _dist });
        _client = _app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
        await _db.DisposeAsync();
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "NetUnify.Frontend.Tests")) + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(_dist).StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Unexpected test cleanup directory.");
        Directory.Delete(_dist, recursive: true);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/jobs")]
    [InlineData("/jobs/0f8fad5b-d9cb-469f-a165-70867728950e")]
    [InlineData("/kaart")]
    [InlineData("/weatherforecast")] // het verwijderde sjabloonendpoint met fictieve gegevens bestaat niet meer
    public async Task SpaRoutesGetIndexHtmlWithoutCaching(string path)
    {
        using var response = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal(IndexHtml, await response.Content.ReadAsStringAsync());
        Assert.True(response.Headers.CacheControl!.NoCache);
        AssertSecurityHeaders(response);
    }

    [Fact]
    public async Task HashedAssetsAreCachedLongAndOtherFilesRevalidate()
    {
        using var asset = await _client.GetAsync("/assets/index-abc123.js");
        Assert.Equal(HttpStatusCode.OK, asset.StatusCode);
        Assert.Equal("text/javascript", asset.Content.Headers.ContentType!.MediaType);
        Assert.Equal("public, max-age=31536000, immutable", asset.Headers.CacheControl!.ToString());
        AssertSecurityHeaders(asset);

        using var arcgis = await _client.GetAsync("/arcgis-assets/worker.js");
        Assert.Equal(HttpStatusCode.OK, arcgis.StatusCode);
        Assert.True(arcgis.Headers.CacheControl!.NoCache);
    }

    [Theory]
    [InlineData("/assets/missing.js")]
    [InlineData("/notes.unknownext")]
    [InlineData("/../appsettings.json")]
    [InlineData("/%2e%2e/appsettings.json")]
    [InlineData("/assets/..%2f..%2fappsettings.json")]
    public async Task MissingUnknownAndTraversalFilesAreNotServed(string path)
    {
        using var response = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("Storage", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/api/v1/bestaat-niet")]
    [InlineData("/health/bestaat-niet")]
    [InlineData("/dev/jobs/sample")]
    [InlineData("/openapi/v1")]
    public async Task ServerPathsKeepTheirOwnNotFound(string path)
    {
        using var response = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("NetUnify-test", await response.Content.ReadAsStringAsync());
        if (path.StartsWith("/api", StringComparison.Ordinal) || path.StartsWith("/health", StringComparison.Ordinal))
        {
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
            Assert.Equal("NOT_FOUND", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task ApiStaysProtectedAndCarriesSecurityHeaders()
    {
        using var sources = await _client.GetAsync("/api/v1/sources");
        Assert.Equal(HttpStatusCode.Unauthorized, sources.StatusCode);
        Assert.Equal("application/problem+json", sources.Content.Headers.ContentType!.MediaType);
        AssertSecurityHeaders(sources);
        using var live = await _client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        AssertSecurityHeaders(live);
    }

    [Fact]
    public async Task OnlyGetAndHeadFallBackToTheApp()
    {
        using var post = await _client.PostAsync("/kaart", new StringContent(""));
        Assert.Equal(HttpStatusCode.NotFound, post.StatusCode);
        using var head = await _client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/kaart"));
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.Empty(await head.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task ExplicitDistPathWithoutIndexIsAConfigurationError()
    {
        var empty = Path.Combine(_dist, "leeg");
        Directory.CreateDirectory(empty);
        await using var app = new ApiFixture(_db, testAuth: false, environment: "Production",
            settings: new Dictionary<string, string?> { ["Frontend:DistPath"] = empty });
        Assert.ThrowsAny<InvalidOperationException>(() => app.CreateClient());
    }

    [Fact]
    public async Task WithoutConfigurationProductionServesNoFrontend()
    {
        await using var app = new ApiFixture(_db, testAuth: false, environment: "Production");
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var root = await client.GetAsync("/kaart");
        Assert.Equal(HttpStatusCode.NotFound, root.StatusCode);
        using var live = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
    }

    private static void AssertSecurityHeaders(HttpResponseMessage response)
    {
        Assert.Equal(FrontendHosting.ContentSecurityPolicy, Assert.Single(response.Headers.GetValues("Content-Security-Policy")));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
        Assert.Equal("strict-origin-when-cross-origin", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
        var csp = FrontendHosting.ContentSecurityPolicy;
        // Alleen WebAssembly (ArcGIS), geen JavaScript-eval en geen inline-scripts.
        Assert.Contains("script-src 'self' 'wasm-unsafe-eval';", csp);
        Assert.DoesNotContain("'unsafe-eval'", csp);
        Assert.DoesNotContain("'unsafe-inline'", csp.Split(';').Single(d => d.Trim().StartsWith("script-src", StringComparison.Ordinal)));
        Assert.Contains("frame-ancestors 'none'", csp);
    }
}

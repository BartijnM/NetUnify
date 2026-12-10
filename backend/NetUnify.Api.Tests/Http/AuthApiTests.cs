using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using NetUnify.Api.Security;
using NetUnify.Api.Tests.Persistence;

namespace NetUnify.Api.Tests.Http;

/// <summary>
/// Echte lokale aanmelding: de testidentiteit staat hier uit (testAuth: false). Accounts worden per
/// test in een tijdelijke database aangemaakt met testwachtwoorden die alleen in deze tests bestaan.
/// </summary>
public sealed class AuthApiTests
{
    private const string AdminPassword = "test-only Admin passphrase 1";
    private const string AnalystPassword = "test-only Analyst passphrase 2";

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        var json = await Json(response);
        Assert.Equal(code, json.GetProperty("code").GetString());
        Assert.False(json.TryGetProperty("exception", out _));
    }

    private static async Task<(PersistenceFixture Db, ApiFixture App)> CreateAsync(string environment = "Development")
    {
        var db = await PersistenceFixture.CreateAsync();
        var app = new ApiFixture(db, testAuth: false, environment: environment);
        var accounts = app.Services.GetRequiredService<LocalAccountService>();
        await accounts.CreateAsync("beheerder", "Admin", AdminPassword, CancellationToken.None);
        await accounts.CreateAsync("analist", "Analyst", AnalystPassword, CancellationToken.None);
        return (db, app);
    }

    private static LocalAccountService Accounts(ApiFixture app) => app.Services.GetRequiredService<LocalAccountService>();

    /// <summary>Client zonder testidentiteit, met een anoniem CSRF-token.</summary>
    private static async Task<HttpClient> BrowserAsync(ApiFixture app)
    {
        var client = app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true
        });
        await RefreshCsrfAsync(client);
        return client;
    }

    private static async Task RefreshCsrfAsync(HttpClient client)
    {
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        var json = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", json.GetProperty("token").GetString());
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string user, string password) =>
        client.PostAsJsonAsync("/api/v1/auth/login", new { userName = user, password });

    private static Task<HttpResponseMessage> SubmitAsync(HttpClient client)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/jobs")
        {
            Content = JsonContent.Create(new { sourceProfile = "liander-lv-sample" })
        };
        message.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        return client.SendAsync(message);
    }

    [Fact]
    public async Task LoginSetsAStrictHttpOnlyCookieAndTheServerDecidesTheRole()
    {
        var (db, app) = await CreateAsync();
        await using var _ = db;
        await using var __ = app;
        using var client = await BrowserAsync(app);

        using var login = await LoginAsync(client, "  Beheerder ", AdminPassword);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var body = await Json(login);
        Assert.Equal("beheerder", body.GetProperty("userName").GetString());
        Assert.Equal("Admin", body.GetProperty("role").GetString());
        Assert.DoesNotContain("pass", (await login.Content.ReadAsStringAsync()).ToLowerInvariant());
        Assert.True(login.Headers.CacheControl!.NoStore);
        var cookie = login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("NetUnify.Session="));
        Assert.Contains("httponly", cookie.ToLowerInvariant());
        Assert.Contains("samesite=strict", cookie.ToLowerInvariant());
        Assert.Contains("path=/", cookie.ToLowerInvariant());
        Assert.DoesNotContain("expires=", cookie.ToLowerInvariant());

        var me = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/me");
        Assert.Equal("Admin", me.GetProperty("role").GetString());
        using var jobs = await client.GetAsync("/api/v1/jobs");
        Assert.Equal(HttpStatusCode.OK, jobs.StatusCode);
    }

    [Fact]
    public async Task ProductionCookieIsSecureAndTestHeadersAreIgnored()
    {
        var (db, app) = await CreateAsync("Production");
        await using var _ = db;
        await using var __ = app;
        using var client = await BrowserAsync(app);
        client.DefaultRequestHeaders.Add("X-Test-Role", "Admin");
        client.DefaultRequestHeaders.Add("X-Test-Actor", "intruder");
        await AssertProblem(await client.GetAsync("/api/v1/auth/me"), HttpStatusCode.Unauthorized, "UNAUTHORIZED");

        using var login = await LoginAsync(client, "analist", AnalystPassword);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Contains("secure", login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("NetUnify.Session=")).ToLowerInvariant());
        var me = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/me");
        Assert.Equal("Analyst", me.GetProperty("role").GetString());
    }

    [Fact]
    public async Task WithoutSessionMeAndDataAre401()
    {
        var (db, app) = await CreateAsync();
        await using var _ = db;
        await using var __ = app;
        using var client = await BrowserAsync(app);
        await AssertProblem(await client.GetAsync("/api/v1/auth/me"), HttpStatusCode.Unauthorized, "UNAUTHORIZED");
        await AssertProblem(await client.GetAsync("/api/v1/assets"), HttpStatusCode.Unauthorized, "UNAUTHORIZED");
        await AssertProblem(await SubmitAsync(client), HttpStatusCode.Unauthorized, "UNAUTHORIZED");
    }

    [Fact]
    public async Task LoginAndLogoutRequireCsrf()
    {
        var (db, app) = await CreateAsync();
        await using var _ = db;
        await using var __ = app;
        using var client = await BrowserAsync(app);
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        using var login = await LoginAsync(client, "beheerder", AdminPassword);
        await AssertProblem(login, HttpStatusCode.BadRequest, "CSRF_INVALID");
        Assert.False(login.Headers.TryGetValues("Set-Cookie", out var cookies) && cookies.Any(c => c.StartsWith("NetUnify.Session=")));

        await RefreshCsrfAsync(client);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, "beheerder", AdminPassword)).StatusCode);
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        await AssertProblem(await client.PostAsync("/api/v1/auth/logout", null), HttpStatusCode.BadRequest, "CSRF_INVALID");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task UnknownUserWrongPasswordAndDisabledAccountGetTheSameAnswer()
    {
        var (db, app) = await CreateAsync();
        await using var _ = db;
        await using var __ = app;
        await Accounts(app).CreateAsync("uitgezet", "Analyst", "test-only Disabled passphrase", CancellationToken.None);
        await Accounts(app).SetDisabledAsync("uitgezet", true, CancellationToken.None);
        using var client = await BrowserAsync(app);
        foreach (var (user, password) in new[]
        {
            ("niemand", AdminPassword), ("beheerder", "wrong password value"), ("uitgezet", "test-only Disabled passphrase"),
            ("../admin", AdminPassword)
        })
            await AssertProblem(await LoginAsync(client, user, password), HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
    }

    [Fact]
    public async Task InvalidLoginBodiesAreRejected()
    {
        var (db, app) = await CreateAsync();
        await using var _ = db;
        await using var __ = app;
        using var client = await BrowserAsync(app);
        await AssertProblem(await client.PostAsJsonAsync("/api/v1/auth/login", new { userName = "beheerder" }),
            HttpStatusCode.BadRequest, "INVALID_REQUEST");
        await AssertProblem(await client.PostAsJsonAsync("/api/v1/auth/login",
            new { userName = "beheerder", password = AdminPassword, role = "Admin" }), HttpStatusCode.BadRequest, "INVALID_REQUEST");
        await AssertProblem(await LoginAsync(client, "beheerder", new string('x', 129)), HttpStatusCode.BadRequest, "INVALID_REQUEST");
    }

    [Fact]
    public async Task AccountIsLockedAfterFiveFailuresUntilTheWindowPasses()
    {
        var (db, app) = await CreateAsync();
        await using var _ = db;
        await using var __ = app;
        using var client = await BrowserAsync(app);
        for (var i = 0; i < 5; i++)
            await AssertProblem(await LoginAsync(client, "beheerder", $"wrong password {i}"), HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        await AssertProblem(await LoginAsync(client, "beheerder", AdminPassword), HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        Assert.NotNull((await Accounts(app).ListAsync(CancellationToken.None)).Single(u => u.UserName == "beheerder").LockedUntil);
        // Een ander account blijft bruikbaar.
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, "analist", AnalystPassword)).StatusCode);

        db.Clock.Set(PersistenceFixture.Now.AddMinutes(16));
        await RefreshCsrfAsync(client);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, "beheerder", AdminPassword)).StatusCode);
    }

    [Fact]
    public async Task SuccessfulLoginResetsTheFailureCount()
    {
        var (db, app) = await CreateAsync();
        await using var _ = db;
        await using var __ = app;
        using var client = await BrowserAsync(app);
        for (var i = 0; i < 4; i++) await LoginAsync(client, "analist", "wrong password value");
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, "analist", AnalystPassword)).StatusCode);
        await RefreshCsrfAsync(client);
        for (var i = 0; i < 4; i++) await LoginAsync(client, "analist", "wrong password value");
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, "analist", AnalystPassword)).StatusCode);
    }

    [Fact]
    public async Task LoginIsRateLimitedPerClientAddress()
    {
        var (db, app) = await CreateAsync();
        await using var _ = db;
        await using var __ = app;
        using var client = await BrowserAsync(app);
        for (var i = 0; i < 10; i++)
            await AssertProblem(await LoginAsync(client, $"gebruiker{i}", "wrong password value"), HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        using var limited = await LoginAsync(client, "beheerder", AdminPassword);
        await AssertProblem(limited, HttpStatusCode.TooManyRequests, "TOO_MANY_ATTEMPTS");
        Assert.Equal("60", limited.Headers.GetValues("Retry-After").Single());
    }

    [Fact]
    public async Task AnalystCannotStartAnImportButAdminCan()
    {
        var (db, app) = await CreateAsync();
        await using var _ = db;
        await using var __ = app;
        using var analyst = await BrowserAsync(app);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(analyst, "analist", AnalystPassword)).StatusCode);
        await RefreshCsrfAsync(analyst);
        await AssertProblem(await SubmitAsync(analyst), HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal(HttpStatusCode.OK, (await analyst.GetAsync("/api/v1/jobs")).StatusCode);

        using var admin = await BrowserAsync(app);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(admin, "beheerder", AdminPassword)).StatusCode);
        await RefreshCsrfAsync(admin);
        using var submitted = await SubmitAsync(admin);
        Assert.Equal(HttpStatusCode.Accepted, submitted.StatusCode);
        var job = Assert.Single(await db.Repository.GetJobsAsync());
        Assert.Equal("beheerder", job.ActorId);
    }

    [Fact]
    public async Task CsrfTokenIsBoundToTheIdentity()
    {
        var (db, app) = await CreateAsync();
        await using var _ = db;
        await using var __ = app;
        using var client = await BrowserAsync(app);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, "beheerder", AdminPassword)).StatusCode);
        // Het anonieme token van vóór het aanmelden geldt niet meer.
        await AssertProblem(await SubmitAsync(client), HttpStatusCode.BadRequest, "CSRF_INVALID");
        await RefreshCsrfAsync(client);
        Assert.Equal(HttpStatusCode.Accepted, (await SubmitAsync(client)).StatusCode);
    }

    [Fact]
    public async Task LogoutEndsTheSessionAlsoForACopiedCookie()
    {
        var (db, app) = await CreateAsync();
        await using var _ = db;
        await using var __ = app;
        using var client = await BrowserAsync(app);
        using var login = await LoginAsync(client, "analist", AnalystPassword);
        var session = login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("NetUnify.Session=")).Split(';')[0];
        using var copy = app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), HandleCookies = false
        });
        copy.DefaultRequestHeaders.Add("Cookie", session);
        Assert.Equal(HttpStatusCode.OK, (await copy.GetAsync("/api/v1/auth/me")).StatusCode);

        await RefreshCsrfAsync(client);
        using var logout = await client.PostAsync("/api/v1/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        await AssertProblem(await client.GetAsync("/api/v1/auth/me"), HttpStatusCode.Unauthorized, "UNAUTHORIZED");
        await AssertProblem(await copy.GetAsync("/api/v1/auth/me"), HttpStatusCode.Unauthorized, "UNAUTHORIZED");
    }

    [Fact]
    public async Task PasswordRoleAndStatusChangesEndExistingSessions()
    {
        var (db, app) = await CreateAsync();
        await using var _ = db;
        await using var __ = app;
        var accounts = Accounts(app);
        using var client = await BrowserAsync(app);

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, "beheerder", AdminPassword)).StatusCode);
        await accounts.SetPasswordAsync("beheerder", "test-only New passphrase 3", CancellationToken.None);
        await AssertProblem(await client.GetAsync("/api/v1/auth/me"), HttpStatusCode.Unauthorized, "UNAUTHORIZED");
        await RefreshCsrfAsync(client);
        await AssertProblem(await LoginAsync(client, "beheerder", AdminPassword), HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, "beheerder", "test-only New passphrase 3")).StatusCode);
        await accounts.SetRoleAsync("beheerder", "Analyst", CancellationToken.None);
        await AssertProblem(await client.GetAsync("/api/v1/auth/me"), HttpStatusCode.Unauthorized, "UNAUTHORIZED");
        await RefreshCsrfAsync(client);
        var relogin = await Json(await LoginAsync(client, "beheerder", "test-only New passphrase 3"));
        Assert.Equal("Analyst", relogin.GetProperty("role").GetString());

        await accounts.SetDisabledAsync("beheerder", true, CancellationToken.None);
        await AssertProblem(await client.GetAsync("/api/v1/auth/me"), HttpStatusCode.Unauthorized, "UNAUTHORIZED");
    }

    [Fact]
    public async Task SessionExpiresAfterThirtyMinutesWithoutSliding()
    {
        var (db, app) = await CreateAsync();
        await using var _ = db;
        await using var __ = app;
        using var client = await BrowserAsync(app);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, "analist", AnalystPassword)).StatusCode);
        db.Clock.Set(PersistenceFixture.Now.AddMinutes(20));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
        db.Clock.Set(PersistenceFixture.Now.AddMinutes(31));
        await AssertProblem(await client.GetAsync("/api/v1/auth/me"), HttpStatusCode.Unauthorized, "UNAUTHORIZED");
    }
}

public sealed class LocalAccountServiceTests
{
    [Theory]
    [InlineData("Beheerder", "beheerder")]
    [InlineData("  demo.admin_1 ", "demo.admin_1")]
    [InlineData("ab", null)]
    [InlineData("-admin", null)]
    [InlineData("admin user", null)]
    [InlineData("../admin", null)]
    [InlineData("ädmin", null)]
    public void UserNamesAreNormalizedAndRestricted(string input, string? expected) =>
        Assert.Equal(expected, LocalAccountService.NormalizeUserName(input));

    [Theory]
    [InlineData("kort", "PASSWORD_TOO_SHORT")]
    [InlineData("aaaaaaaaaaaaaaaa", "PASSWORD_TOO_SIMPLE")]
    [InlineData("mijn beheerder wachtwoord", "PASSWORD_CONTAINS_USERNAME")]
    [InlineData("een lange zin als wachtwoord", null)]
    public void PasswordRulesAreChecked(string password, string? expected) =>
        Assert.Equal(expected, LocalAccountService.CheckPassword(password, "beheerder"));

    // Windows PowerShell 5.1 zet bij een pipe een BOM vóór de tekst; die mag geen deel van het wachtwoord worden.
    [Theory]
    [InlineData("﻿een lange zin als wachtwoord\r\n", true, "een lange zin als wachtwoord")]
    [InlineData("een lange zin als wachtwoord\r\ntweede regel", false, "een lange zin als wachtwoord")]
    [InlineData("wachtwoord met één accent\n", true, "wachtwoord met één accent")]
    [InlineData("﻿\r\n", false, null)]
    [InlineData("", false, null)]
    public void RedirectedPasswordIsReadAsUtf8WithoutByteOrderMark(string input, bool withBom, string? expected)
    {
        var bytes = new System.Text.UTF8Encoding(withBom).GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(input)).ToArray();
        Assert.Equal(expected, NetUnify.Api.Security.AccountMaintenance.PasswordFromRedirectedInput(new MemoryStream(bytes)));
    }

    [Fact]
    public async Task ThereIsNoDefaultAccountAndPasswordsAreOnlyStoredHashed()
    {
        await using var db = await PersistenceFixture.CreateAsync();
        var accounts = new LocalAccountService(db.Factory, db.Clock, new LocalAuthOptions());
        Assert.Empty(await accounts.ListAsync(CancellationToken.None));

        await accounts.CreateAsync("beheerder", "Admin", "test-only Admin passphrase 1", CancellationToken.None);
        var error = await Assert.ThrowsAsync<LocalAccountException>(() =>
            accounts.CreateAsync("BEHEERDER", "Analyst", "test-only Other passphrase", CancellationToken.None));
        Assert.Equal("USER_EXISTS", error.Code);
        Assert.Equal("INVALID_ROLE", (await Assert.ThrowsAsync<LocalAccountException>(() =>
            accounts.CreateAsync("tweede", "Root", "test-only Other passphrase", CancellationToken.None))).Code);

        await using var context = await db.Factory.CreateDbContextAsync();
        var stored = Assert.Single(context.LocalUsers);
        Assert.DoesNotContain("passphrase", stored.PasswordHash);
        Assert.StartsWith("AQAAAA", stored.PasswordHash); // ASP.NET Core Identity V3 (PBKDF2)
        Assert.Equal(32, stored.SecurityStamp.Length);
    }
}

using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetUnify.Api.Execution;
using NetUnify.Api.Persistence;
using NetUnify.Api.Tests.Execution;
using NetUnify.Api.Tests.Persistence;

namespace NetUnify.Api.Tests.Http;

public sealed class ApiFixture(PersistenceFixture database, bool worker = false, bool testAuth = true,
    string environment = "Development", string? keyDirectory = null,
    IReadOnlyDictionary<string, string?>? settings = null) : WebApplicationFactory<Program>
{
    private readonly string _keys = keyDirectory ?? Path.Combine(Path.GetTempPath(),
        "NetUnify.Api.Keys", Guid.NewGuid().ToString("N"));
    public PersistenceFixture Database => database;

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var values = new Dictionary<string, string?>
        {
            ["Storage:Provider"] = database.Options.Provider,
            ["Storage:ConnectionString"] = database.Options.ConnectionString,
            ["Api:KeyRingPath"] = _keys
        };
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>()) values[key] = value;
        builder.ConfigureHostConfiguration(config => config.AddInMemoryCollection(values));
        return base.CreateHost(builder);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<JobStorageOptions>();
            services.AddSingleton(database.Options);
            services.RemoveAll<JobDbContextFactory>();
            services.AddSingleton(database.Factory);
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(database.Clock);
            services.RemoveAll<ImportWorkerOptions>();
            services.AddSingleton(WorkerFixture.Options());
            services.RemoveAll<IDurableImportJobRepository>();
            services.AddScoped<IDurableImportJobRepository>(_ => database.Repository);
            services.RemoveAll<IDataProtectionProvider>();
            services.AddSingleton<IDataProtectionProvider>(
                DataProtectionProvider.Create(new DirectoryInfo(_keys), config => config.SetApplicationName("NetUnify")));
            services.RemoveAll<IImportSourceExecutor>();
            services.AddSingleton<IImportSourceExecutor>(new DelegateSource((job, _) =>
                Task.FromResult(WorkerFixture.Output(job, database.Clock))));
            if (!worker)
                foreach (var descriptor in services.Where(d => d.ServiceType == typeof(IHostedService)
                    && d.ImplementationType == typeof(ImportWorker)).ToArray()) services.Remove(descriptor);
            if (testAuth)
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = TestAuthentication.Scheme;
                    options.DefaultChallengeScheme = TestAuthentication.Scheme;
                    options.DefaultForbidScheme = TestAuthentication.Scheme;
                }).AddScheme<AuthenticationSchemeOptions, TestAuthentication>(TestAuthentication.Scheme, _ => { });
            services.AddLogging(logging => logging.ClearProviders());
        });
    }

    public async Task<HttpClient> ClientAsync(string? role = "Admin", string actor = "api-admin", bool csrf = true)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true
        });
        if (role is not null) client.DefaultRequestHeaders.Add("X-Test-Role", role);
        client.DefaultRequestHeaders.Add("X-Test-Actor", actor);
        if (csrf)
        {
            var json = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", json.GetProperty("token").GetString());
        }
        return client;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (keyDirectory is null && Directory.Exists(_keys))
        {
            var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "NetUnify.Api.Keys")) + Path.DirectorySeparatorChar;
            if (!Path.GetFullPath(_keys).StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Unexpected key cleanup directory.");
            foreach (var file in Directory.GetFiles(_keys)) File.Delete(file);
            Directory.Delete(_keys);
        }
    }

    // Only the test assembly registers this scheme. The application never interprets these headers.
    private sealed class TestAuthentication(
        IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public new const string Scheme = "TestOnly";
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-Role", out var role))
                return Task.FromResult(AuthenticateResult.NoResult());
            var actor = Request.Headers["X-Test-Actor"].ToString();
            var claims = new List<Claim>
            {
                new(ClaimTypes.Name, actor), new(ClaimTypes.Role, role.ToString())
            };
            if (actor.Length != 0) claims.Add(new(ClaimTypes.NameIdentifier, actor));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(
                new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme)), Scheme)));
        }
    }
}

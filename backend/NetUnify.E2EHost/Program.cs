using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NetUnify.Api.Connectors;
using NetUnify.Api.Persistence;
using NetUnify.Api.Security;

namespace NetUnify.E2EHost;

/// <summary>
/// Testhost voor de browsertests in frontend/e2e. Start de ECHTE NetUnify-app (Production-instellingen,
/// Secure-cookies, CSP, worker aan) op https://localhost:&lt;poort&gt; met:
/// - een tijdelijke SQLite-database, sleutelmap en Stedin-shapefile in %TEMP%/NetUnify.E2E/&lt;id&gt;;
/// - twee accounts (beheerder/Admin, analist/Analyst) met wachtwoorden uit de omgeving;
/// - vaste bronantwoorden voor Liander en Enexis in plaats van netwerkverkeer (zie FixtureSources);
/// - een tijdelijk, in het geheugen gemaakt certificaat voor localhost.
/// Alleen de netwerkhandlers van de bronconnectors en Kestrel wijken af; de rest is de gewone app.
/// Bewust geen top-level statements: zo verwijst Program hieronder naar de API, niet naar deze host.
/// </summary>
public static class E2EHostProgram
{
    public static async Task<int> Main()
    {
        var port = int.TryParse(Environment.GetEnvironmentVariable("NETUNIFY_E2E_PORT"), out var p) ? p : 5288;
        var dist = Environment.GetEnvironmentVariable("NETUNIFY_E2E_DIST");
        var adminPassword = Environment.GetEnvironmentVariable("NETUNIFY_E2E_ADMIN_PASSWORD");
        var analystPassword = Environment.GetEnvironmentVariable("NETUNIFY_E2E_ANALYST_PASSWORD");
        if (string.IsNullOrWhiteSpace(dist) || !File.Exists(Path.Combine(dist, "index.html")))
        {
            Console.Error.WriteLine("NETUNIFY_E2E_DIST moet naar een gebouwde frontend (frontend/dist) wijzen.");
            return 1;
        }
        if (string.IsNullOrEmpty(adminPassword) || string.IsNullOrEmpty(analystPassword))
        {
            Console.Error.WriteLine("NETUNIFY_E2E_ADMIN_PASSWORD en NETUNIFY_E2E_ANALYST_PASSWORD zijn verplicht.");
            return 1;
        }

        var root = Path.Combine(Path.GetTempPath(), "NetUnify.E2E");
        RemoveStaleRuns(root);
        var work = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);

        // Configuratie zoals bij een echte installatie: omgevingsvariabelen gaan boven appsettings.json.
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Production");
        Environment.SetEnvironmentVariable("Storage__Provider", "Sqlite");
        Environment.SetEnvironmentVariable("Storage__ConnectionString",
            $"Data Source={Path.Combine(work, "e2e.db")};Foreign Keys=True");
        Environment.SetEnvironmentVariable("Api__KeyRingPath", Path.Combine(work, "keys"));
        Environment.SetEnvironmentVariable("Frontend__DistPath", Path.GetFullPath(dist));
        Environment.SetEnvironmentVariable("Worker__StedinShapefilePath",
            FixtureSources.WriteStedinShapefile(Path.Combine(work, "stedin")));
        // Ruime grens: de browsertests melden een paar keer verkeerd aan om de foutmelding te controleren.
        Environment.SetEnvironmentVariable("Auth__LoginAttemptsPerMinute", "60");

        using var certificate = CreateLocalhostCertificate();
        var exitCode = 0;
        try
        {
            // Stap 1: migreren en accounts aanmaken, zonder worker en zonder netwerkpoort.
            Environment.SetEnvironmentVariable("Worker__Enabled", "false");
            await using (var setup = new E2EFactory())
            {
                await setup.Services.GetRequiredService<JobDbContextFactory>().MigrateAsync();
                var accounts = setup.Services.GetRequiredService<LocalAccountService>();
                await accounts.CreateAsync("beheerder", "Admin", adminPassword, CancellationToken.None);
                await accounts.CreateAsync("analist", "Analyst", analystPassword, CancellationToken.None);
            }

            // Stap 2: de app met worker op https://localhost:<poort>.
            Environment.SetEnvironmentVariable("Worker__Enabled", "true");
            await using var app = new E2EFactory();
            app.UseKestrel(options => options.ListenLocalhost(port, endpoint => endpoint.UseHttps(certificate)));
            app.StartServer();
            Console.WriteLine($"NETUNIFY_E2E_READY https://localhost:{port}");

            using var stop = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
            AppDomain.CurrentDomain.ProcessExit += (_, _) => stop.Cancel();
            try { await Task.Delay(Timeout.Infinite, stop.Token); } catch (OperationCanceledException) { }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("E2E-host gestopt: " + ex.GetType().Name + ": " + ex.Message);
            exitCode = 1;
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            TryDelete(work, root);
        }
        return exitCode;
    }

    private static X509Certificate2 CreateLocalhostCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        names.AddIpAddress(IPAddress.IPv6Loopback);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));
        // Via PKCS#12 laden: SChannel op Windows werkt niet met de kortstondige sleutel uit CreateSelfSigned.
        return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12), null);
    }

    /// <summary>
    /// Ruimt mappen van eerdere runs op, alleen onder %TEMP%/NetUnify.E2E. Playwright stopt de host hard,
    /// zodat de eigen opruiming dan niet draait; een run duurt minuten, dus twee uur oud is zeker afgelopen.
    /// </summary>
    private static void RemoveStaleRuns(string root)
    {
        if (!Directory.Exists(root)) return;
        foreach (var directory in Directory.GetDirectories(root))
            if (Directory.GetCreationTimeUtc(directory) < DateTime.UtcNow.AddHours(-2)) TryDelete(directory, root);
    }

    private static void TryDelete(string directory, string root)
    {
        var full = Path.GetFullPath(directory);
        if (!full.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return;
        try { Directory.Delete(full, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

/// <summary>De echte app; alleen de netwerkhandlers van de bronconnectors wijken af (Kestrel stelt Main in).</summary>
internal sealed class E2EFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseContentRoot(ApiProjectDirectory());
        builder.UseEnvironment("Production");
        builder.ConfigureTestServices(services =>
        {
            services.AddHttpClient(nameof(LianderConnector)).ConfigurePrimaryHttpMessageHandler(FixtureSources.Liander);
            services.AddHttpClient(nameof(EnexisConnector)).ConfigurePrimaryHttpMessageHandler(FixtureSources.Enexis);
        });
    }

    /// <summary>backend/NetUnify.Api, gezocht vanaf de uitvoermap van deze host (backend/NetUnify.E2EHost/bin/...).</summary>
    private static string ApiProjectDirectory()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "NetUnify.Api");
            if (File.Exists(Path.Combine(candidate, "NetUnify.Api.csproj"))) return candidate;
        }
        throw new DirectoryNotFoundException("backend/NetUnify.Api is niet gevonden vanaf de E2E-host.");
    }
}

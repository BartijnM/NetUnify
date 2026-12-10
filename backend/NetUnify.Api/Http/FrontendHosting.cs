using Microsoft.Extensions.FileProviders;

namespace NetUnify.Api.Http;

/// <summary>
/// Serveert de gebouwde frontend (frontend/dist) vanaf dezelfde origin als de API, zodat cookies,
/// CSRF en de API zonder CORS samenwerken. Onbekende niet-API-paden krijgen index.html (SPA-routes);
/// /api, /health, /dev en /openapi krijgen nooit index.html maar hun eigen 404 (bij /api en /health
/// als Problem Details).
/// </summary>
public static class FrontendHosting
{
    /// <summary>
    /// Content-Security-Policy voor de app. Scripts en workers alleen van de eigen origin (ArcGIS-assets
    /// worden zelf gehost); de OpenStreetMap-tegelserver is de enige externe bron. Inline-stijlen zijn
    /// nodig voor de ArcGIS-kaartcomponenten; inline-scripts en eval niet. 'wasm-unsafe-eval' staat alleen
    /// WebAssembly toe (geen JavaScript-eval): de ArcGIS-MapView weigert te starten zonder.
    /// </summary>
    public const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data: blob: https://tile.openstreetmap.org; font-src 'self' data:; " +
        "connect-src 'self' https://tile.openstreetmap.org; worker-src 'self' blob:; " +
        "object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    private static readonly string[] ServerPrefixes = ["/api", "/health", "/dev", "/openapi"];

    /// <summary>
    /// Map met index.html, of null als er geen frontend geserveerd wordt. Frontend:DistPath is
    /// expliciet; zonder die instelling gebruikt alleen Development frontend/dist in de repo, als
    /// die gebouwd is. Een expliciet pad zonder index.html is een configuratiefout.
    /// </summary>
    public static string? ResolveDistPath(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var configured = configuration["Frontend:DistPath"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var path = Path.GetFullPath(configured, environment.ContentRootPath);
            if (!File.Exists(Path.Combine(path, "index.html")))
                throw new InvalidOperationException("Frontend:DistPath must contain a built index.html.");
            return path;
        }
        if (!environment.IsDevelopment()) return null;
        var development = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", "..", "frontend", "dist"));
        return File.Exists(Path.Combine(development, "index.html")) ? development : null;
    }

    /// <summary>Beveiligingskoppen voor ieder antwoord; vóór alle andere middleware plaatsen.</summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) => app.Use((context, next) =>
    {
        var headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers.XFrameOptions = "DENY";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        headers.ContentSecurityPolicy = ContentSecurityPolicy;
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
        return next(context);
    });

    /// <summary>Statische bestanden uit dist; geen directory listing en geen onbekende bestandstypen.</summary>
    public static IApplicationBuilder UseFrontendFiles(this IApplicationBuilder app, string? distPath)
    {
        if (distPath is null) return app;
        return app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(distPath),
            OnPrepareResponse = context =>
            {
                // Vite zet een inhoudshash in de bestandsnamen onder /assets: die mogen lang in de cache.
                context.Context.Response.Headers.CacheControl =
                    context.Context.Request.Path.StartsWithSegments("/assets")
                        ? "public, max-age=31536000, immutable"
                        : "no-cache";
            }
        });
    }

    /// <summary>SPA-terugval: index.html voor GET/HEAD op een niet-API-pad zonder bestandsextensie.</summary>
    public static IEndpointRouteBuilder MapFrontendFallback(this IEndpointRouteBuilder endpoints, string? distPath)
    {
        if (distPath is null) return endpoints;
        var index = Path.Combine(distPath, "index.html");
        endpoints.MapFallback(async context =>
        {
            var path = context.Request.Path;
            if (!(HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
                || ServerPrefixes.Any(prefix => path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.Headers.CacheControl = "no-cache";
            if (HttpMethods.IsHead(context.Request.Method)) return;
            await context.Response.SendFileAsync(index, context.RequestAborted);
        }).AllowAnonymous();
        return endpoints;
    }
}

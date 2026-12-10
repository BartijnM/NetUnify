using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using NetUnify.Api.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace NetUnify.Api.Http;

public static class ApiSecurity
{
    public const string Reader = "AssetReader";
    public const string Admin = "ImportAdmin";

    public static IServiceCollection AddApiSecurity(this IServiceCollection services,
        IConfiguration configuration, IWebHostEnvironment environment)
    {
        var path = configuration["Api:KeyRingPath"] ?? Path.GetFullPath(Path.Combine(
            environment.ContentRootPath, "..", "..", "data", "keys"));
        services.AddDataProtection().SetApplicationName("NetUnify")
            .PersistKeysToFileSystem(new DirectoryInfo(path));
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
        {
            options.Cookie.Name = "NetUnify.Session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = environment.IsDevelopment()
                ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
            options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
            options.SlidingExpiration = false;
            options.Cookie.Path = "/";
            options.Events.OnRedirectToLogin = ctx => ApiErrors.WriteAsync(ctx.HttpContext, 401, "UNAUTHORIZED");
            options.Events.OnRedirectToAccessDenied = ctx => ApiErrors.WriteAsync(ctx.HttpContext, 403, "FORBIDDEN");
            // Iedere aanvraag: bestaat het account nog, is het actief en horen stempel en rol nog bij de
            // cookie? Na uitloggen, wachtwoord-/rolwijziging of uitschakelen wordt een oude cookie geweigerd.
            options.Events.OnValidatePrincipal = async ctx =>
            {
                var principal = ctx.Principal;
                var name = principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                var user = principal is null || name is null ? null : await ctx.HttpContext.RequestServices
                    .GetRequiredService<LocalAccountService>().FindActiveAsync(name, ctx.HttpContext.RequestAborted);
                if (principal is null || user is null
                    || user.SecurityStamp != principal.FindFirstValue(LocalAccountService.StampClaim)
                    || user.Role != principal.FindFirstValue(ClaimTypes.Role))
                {
                    ctx.RejectPrincipal();
                    await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                }
            };
        });
        var auth = configuration.GetSection("Auth").Get<LocalAuthOptions>() ?? new LocalAuthOptions();
        auth.Validate();
        services.AddSingleton(auth);
        services.AddSingleton<LocalAccountService>();
        services.AddRateLimiter(options =>
        {
            options.AddPolicy(AuthController.LoginRateLimit, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = auth.LoginAttemptsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
                }));
            options.OnRejected = (context, _) =>
            {
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                context.HttpContext.Response.Headers.RetryAfter = "60";
                return new ValueTask(Results.Json(ApiErrors.Problem(context.HttpContext, 429, "TOO_MANY_ATTEMPTS"),
                    statusCode: 429, contentType: "application/problem+json").ExecuteAsync(context.HttpContext));
            };
        });
        services.AddAuthorization(options =>
        {
            options.AddPolicy(Reader, policy => policy.RequireAuthenticatedUser()
                .RequireClaim(ClaimTypes.NameIdentifier).RequireRole("Analyst", "Admin"));
            options.AddPolicy(Admin, policy => policy.RequireAuthenticatedUser()
                .RequireClaim(ClaimTypes.NameIdentifier).RequireRole("Admin"));
        });
        services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-CSRF-TOKEN";
            options.Cookie.Name = "NetUnify.Csrf";
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = environment.IsDevelopment()
                ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        });
        services.AddScoped<ApiAntiforgeryFilter>();
        return services;
    }
}

public sealed class ApiAntiforgeryFilter(IAntiforgery antiforgery) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        try { await antiforgery.ValidateRequestAsync(context.HttpContext); }
        catch (AntiforgeryValidationException)
        {
            context.Result = new ObjectResult(ApiErrors.Problem(context.HttpContext, 400, "CSRF_INVALID"))
            { StatusCode = 400, ContentTypes = { "application/problem+json" } };
        }
    }
}

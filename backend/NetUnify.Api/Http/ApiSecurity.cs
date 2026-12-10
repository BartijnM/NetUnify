using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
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
            options.Events.OnRedirectToLogin = ctx => ApiErrors.WriteAsync(ctx.HttpContext, 401, "UNAUTHORIZED");
            options.Events.OnRedirectToAccessDenied = ctx => ApiErrors.WriteAsync(ctx.HttpContext, 403, "FORBIDDEN");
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

[ApiController]
[Route("api/v1/auth")]
[Microsoft.AspNetCore.Authorization.AllowAnonymous]
public sealed class AuthBootstrapController(IAntiforgery antiforgery) : ControllerBase
{
    [HttpGet("csrf")]
    public object Csrf()
    {
        Response.Headers.CacheControl = "no-store";
        return new { token = antiforgery.GetAndStoreTokens(HttpContext).RequestToken };
    }
}

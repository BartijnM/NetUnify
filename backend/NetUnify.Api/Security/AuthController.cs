using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NetUnify.Api.Http;

namespace NetUnify.Api.Security;

public sealed record LoginRequest(
    [Required, StringLength(64)] string UserName,
    [Required, StringLength(LocalAccountService.MaxPasswordLength)] string Password);

public sealed record SessionDto(string UserName, string Role);

/// <summary>
/// Lokale aanmelding: csrf (bootstrap), login, me en logout. Login is anoniem bereikbaar maar
/// CSRF-beveiligd en begrensd per IP-adres en per account. Na in- of uitloggen hoort de client
/// een nieuw CSRF-token op te halen, omdat het token aan de identiteit gebonden is.
/// </summary>
[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(IAntiforgery antiforgery, LocalAccountService accounts) : ControllerBase
{
    public const string LoginRateLimit = "login";

    [HttpGet("csrf")]
    [AllowAnonymous]
    public object Csrf()
    {
        Response.Headers.CacheControl = "no-store";
        return new { token = antiforgery.GetAndStoreTokens(HttpContext).RequestToken };
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(LoginRateLimit)]
    [ServiceFilter(typeof(ApiAntiforgeryFilter))]
    public async Task<SessionDto> Login(LoginRequest request, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var outcome = await accounts.VerifyAsync(request.UserName, request.Password, ct);
        if (outcome is not { Kind: LoginOutcomeKind.Success, User: { } user })
            throw new ApiException(401, "INVALID_CREDENTIALS");
        // Nieuwe cookie met nieuwe ticket: een eventuele eerdere sessie in deze browser vervalt.
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            LocalAccountService.CreatePrincipal(user, CookieAuthenticationDefaults.AuthenticationScheme),
            new AuthenticationProperties { IsPersistent = false, AllowRefresh = false });
        return new SessionDto(user.UserName, user.Role);
    }

    [HttpGet("me")]
    [Authorize(Policy = ApiSecurity.Reader)]
    public SessionDto Me()
    {
        Response.Headers.CacheControl = "no-store";
        return new SessionDto(User.FindFirstValue(ClaimTypes.NameIdentifier)!, User.FindFirstValue(ClaimTypes.Role)!);
    }

    /// <summary>Beëindigt alle sessies van dit account (ook een gekopieerde cookie) en wist de cookie.</summary>
    [HttpPost("logout")]
    [Authorize(Policy = ApiSecurity.Reader)]
    [ServiceFilter(typeof(ApiAntiforgeryFilter))]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var userName = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userName is not null && LocalAccountService.NormalizeUserName(userName) is not null)
        {
            try { await accounts.EndSessionsAsync(userName, ct); }
            catch (LocalAccountException) { /* account al verwijderd of gewijzigd: cookie toch wissen */ }
        }
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }
}

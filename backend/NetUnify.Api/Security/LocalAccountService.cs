using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Security;

/// <summary>Instellingen voor lokale aanmelding (sectie Auth).</summary>
public sealed class LocalAuthOptions
{
    /// <summary>Mislukte pogingen per account voordat het tijdelijk wordt geblokkeerd.</summary>
    public int MaxFailedAttempts { get; set; } = 5;
    public int LockoutMinutes { get; set; } = 15;
    /// <summary>Loginverzoeken per minuut per IP-adres (alle accounts samen).</summary>
    public int LoginAttemptsPerMinute { get; set; } = 10;

    public void Validate()
    {
        if (MaxFailedAttempts is < 1 or > 100 || LockoutMinutes is < 1 or > 1440 || LoginAttemptsPerMinute is < 1 or > 1000)
            throw new InvalidOperationException("Auth settings are out of range.");
    }
}

public enum LoginOutcomeKind { Success, Invalid }

public sealed record LoginOutcome(LoginOutcomeKind Kind, LocalUserEntity? User = null);

public sealed record LocalUserInfo(string UserName, string Role, bool Disabled, DateTimeOffset? LockedUntil, DateTimeOffset CreatedAt);

/// <summary>Fout bij accountbeheer, met een veilige code voor de beheerder.</summary>
public sealed class LocalAccountException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

/// <summary>
/// Lokale accounts met gehashte wachtwoorden. Er bestaat geen standaardaccount; accounts worden
/// alleen via de beheeropdracht (--account-action) aangemaakt.
/// </summary>
public sealed partial class LocalAccountService(JobDbContextFactory factory, TimeProvider clock, LocalAuthOptions options)
{
    public const string StampClaim = "netunify:stamp";
    public static readonly IReadOnlyList<string> Roles = ["Analyst", "Admin"];
    public const int MinPasswordLength = 12;
    public const int MaxPasswordLength = 128;

    private static readonly PasswordHasher<LocalUserEntity> Hasher = new();
    // Hash van een willekeurig wachtwoord: onbekende accounts kosten even veel rekentijd als bekende.
    private static readonly Lazy<string> DummyHash = new(() =>
        Hasher.HashPassword(new LocalUserEntity(), Convert.ToBase64String(Guid.NewGuid().ToByteArray())));

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{2,63}$")]
    private static partial Regex UserNamePattern();

    /// <summary>Genormaliseerde gebruikersnaam of null als hij niet aan het patroon voldoet.</summary>
    public static string? NormalizeUserName(string? userName)
    {
        var normalized = userName?.Trim().ToLowerInvariant();
        return normalized is not null && UserNamePattern().IsMatch(normalized) ? normalized : null;
    }

    /// <summary>null als het wachtwoord voldoet, anders een foutcode.</summary>
    public static string? CheckPassword(string password, string userName)
    {
        if (password.Length < MinPasswordLength) return "PASSWORD_TOO_SHORT";
        if (password.Length > MaxPasswordLength) return "PASSWORD_TOO_LONG";
        if (password.Contains(userName, StringComparison.OrdinalIgnoreCase)) return "PASSWORD_CONTAINS_USERNAME";
        if (password.Distinct().Count() < 5) return "PASSWORD_TOO_SIMPLE";
        return null;
    }

    public static ClaimsPrincipal CreatePrincipal(LocalUserEntity user, string scheme) => new(new ClaimsIdentity(
    [
        new Claim(ClaimTypes.NameIdentifier, user.UserName),
        new Claim(ClaimTypes.Name, user.UserName),
        new Claim(ClaimTypes.Role, user.Role),
        new Claim(StampClaim, user.SecurityStamp)
    ], scheme, ClaimTypes.Name, ClaimTypes.Role));

    /// <summary>
    /// Controleert gebruikersnaam en wachtwoord. Onbekend, uitgeschakeld, geblokkeerd en onjuist geven
    /// allemaal Invalid, zodat de reactie niet verraadt welke accounts bestaan.
    /// </summary>
    public async Task<LoginOutcome> VerifyAsync(string? userName, string? password, CancellationToken ct)
    {
        var name = NormalizeUserName(userName);
        if (name is null || string.IsNullOrEmpty(password) || password.Length > MaxPasswordLength)
            return Fail();

        for (var attempt = 0; attempt < 3; attempt++)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var user = await db.LocalUsers.SingleOrDefaultAsync(u => u.UserName == name, ct);
            var now = clock.GetUtcNow();
            if (user is null || user.Disabled) return Fail(password);
            if (user.LockedUntilUtcTicks is { } until && until > now.UtcTicks) return Fail(password);

            var result = Hasher.VerifyHashedPassword(user, user.PasswordHash, password);
            if (result == PasswordVerificationResult.Failed)
            {
                user.FailedAttempts++;
                if (user.FailedAttempts >= options.MaxFailedAttempts)
                {
                    user.FailedAttempts = 0;
                    user.LockedUntilUtcTicks = now.AddMinutes(options.LockoutMinutes).UtcTicks;
                }
            }
            else
            {
                if (result == PasswordVerificationResult.SuccessRehashNeeded)
                    user.PasswordHash = Hasher.HashPassword(user, password);
                user.FailedAttempts = 0;
                user.LockedUntilUtcTicks = null;
            }
            user.Revision++;
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                continue; // gelijktijdige poging: opnieuw lezen en tellen
            }
            return result == PasswordVerificationResult.Failed
                ? new LoginOutcome(LoginOutcomeKind.Invalid)
                : new LoginOutcome(LoginOutcomeKind.Success, user);
        }
        return new LoginOutcome(LoginOutcomeKind.Invalid);
    }

    private static LoginOutcome Fail(string? password = null)
    {
        Hasher.VerifyHashedPassword(new LocalUserEntity(), DummyHash.Value, password ?? "");
        return new LoginOutcome(LoginOutcomeKind.Invalid);
    }

    /// <summary>Actief account dat bij de sessie hoort, of null (onbekend of uitgeschakeld).</summary>
    public async Task<LocalUserEntity?> FindActiveAsync(string userName, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var user = await db.LocalUsers.AsNoTracking().SingleOrDefaultAsync(u => u.UserName == userName, ct);
        return user is { Disabled: false } ? user : null;
    }

    public async Task CreateAsync(string userName, string role, string password, CancellationToken ct)
    {
        var name = NormalizeUserName(userName) ?? throw new LocalAccountException("INVALID_USERNAME");
        CheckRole(role);
        if (CheckPassword(password, name) is { } problem) throw new LocalAccountException(problem);
        await using var db = await factory.CreateDbContextAsync(ct);
        if (await db.LocalUsers.AnyAsync(u => u.UserName == name, ct)) throw new LocalAccountException("USER_EXISTS");
        var user = new LocalUserEntity
        {
            Id = Guid.NewGuid(), UserName = name, Role = role, SecurityStamp = NewStamp(),
            CreatedAtUtcTicks = clock.GetUtcNow().UtcTicks
        };
        user.PasswordHash = Hasher.HashPassword(user, password);
        db.LocalUsers.Add(user);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            throw new LocalAccountException("USER_EXISTS");
        }
    }

    public Task SetPasswordAsync(string userName, string password, CancellationToken ct) => UpdateAsync(userName, user =>
    {
        if (CheckPassword(password, user.UserName) is { } problem) throw new LocalAccountException(problem);
        user.PasswordHash = Hasher.HashPassword(user, password);
        user.FailedAttempts = 0;
        user.LockedUntilUtcTicks = null;
    }, ct);

    public Task SetRoleAsync(string userName, string role, CancellationToken ct) => UpdateAsync(userName, user =>
    {
        CheckRole(role);
        user.Role = role;
    }, ct);

    public Task SetDisabledAsync(string userName, bool disabled, CancellationToken ct) =>
        UpdateAsync(userName, user => user.Disabled = disabled, ct);

    public Task UnlockAsync(string userName, CancellationToken ct) => UpdateAsync(userName, user =>
    {
        user.FailedAttempts = 0;
        user.LockedUntilUtcTicks = null;
    }, ct, rotateStamp: false);

    /// <summary>Maakt alle bestaande sessies van dit account ongeldig (uitloggen).</summary>
    public Task EndSessionsAsync(string userName, CancellationToken ct) => UpdateAsync(userName, _ => { }, ct);

    public async Task<IReadOnlyList<LocalUserInfo>> ListAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var users = await db.LocalUsers.AsNoTracking().OrderBy(u => u.UserName).ToListAsync(ct);
        var now = clock.GetUtcNow().UtcTicks;
        return users.Select(u => new LocalUserInfo(u.UserName, u.Role, u.Disabled,
            u.LockedUntilUtcTicks is { } t && t > now ? new DateTimeOffset(t, TimeSpan.Zero) : null,
            new DateTimeOffset(u.CreatedAtUtcTicks, TimeSpan.Zero))).ToList();
    }

    private async Task UpdateAsync(string userName, Action<LocalUserEntity> change, CancellationToken ct, bool rotateStamp = true)
    {
        var name = NormalizeUserName(userName) ?? throw new LocalAccountException("INVALID_USERNAME");
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            var user = await db.LocalUsers.SingleOrDefaultAsync(u => u.UserName == name, ct)
                ?? throw new LocalAccountException("USER_NOT_FOUND");
            change(user);
            if (rotateStamp) user.SecurityStamp = NewStamp();
            user.Revision++;
            try
            {
                await db.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateConcurrencyException)
            {
            }
        }
        throw new LocalAccountException("CONCURRENT_UPDATE");
    }

    private static void CheckRole(string role)
    {
        if (!Roles.Contains(role)) throw new LocalAccountException("INVALID_ROLE");
    }

    private static string NewStamp() => Convert.ToHexString(Guid.NewGuid().ToByteArray());
}

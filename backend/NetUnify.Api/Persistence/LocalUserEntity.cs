namespace NetUnify.Api.Persistence;

/// <summary>
/// Lokaal demo-account. Het wachtwoord staat alleen als PBKDF2-hash (ASP.NET Core Identity
/// PasswordHasher) opgeslagen. SecurityStamp verandert bij wachtwoord-, rol- of statuswijziging en
/// bij uitloggen, zodat bestaande sessiecookies daarna worden geweigerd.
/// </summary>
public sealed class LocalUserEntity
{
    public Guid Id { get; set; }
    /// <summary>Genormaliseerd: kleine letters, cijfers, punt, streepje, underscore.</summary>
    public string UserName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    /// <summary>Analyst of Admin; de server bepaalt de rol.</summary>
    public string Role { get; set; } = "";
    public string SecurityStamp { get; set; } = "";
    public int FailedAttempts { get; set; }
    public long? LockedUntilUtcTicks { get; set; }
    public bool Disabled { get; set; }
    public long CreatedAtUtcTicks { get; set; }
    public long Revision { get; set; }
}

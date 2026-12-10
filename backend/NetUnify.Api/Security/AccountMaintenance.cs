using System.Text;
using Microsoft.EntityFrameworkCore;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Security;

/// <summary>
/// Beheer van lokale accounts vanaf de opdrachtregel, zonder HTTP-server:
/// --account-action=create|set-password|set-role|disable|enable|unlock|list
/// met --account-user=naam en (bij create/set-role) --account-role=Analyst|Admin.
/// Een wachtwoord komt nooit als argument binnen (shellgeschiedenis); het wordt verborgen
/// gevraagd, of bij omgeleide invoer als eerste regel van stdin gelezen.
/// </summary>
public static class AccountMaintenance
{
    private static readonly Dictionary<string, string> Messages = new()
    {
        ["INVALID_USERNAME"] = "Ongeldige gebruikersnaam: 3-64 tekens, kleine letters, cijfers, punt, streepje of underscore; begint met letter of cijfer.",
        ["INVALID_ROLE"] = "Ongeldige rol: gebruik Analyst of Admin.",
        ["PASSWORD_TOO_SHORT"] = $"Wachtwoord te kort: minimaal {LocalAccountService.MinPasswordLength} tekens.",
        ["PASSWORD_TOO_LONG"] = $"Wachtwoord te lang: maximaal {LocalAccountService.MaxPasswordLength} tekens.",
        ["PASSWORD_CONTAINS_USERNAME"] = "Het wachtwoord mag de gebruikersnaam niet bevatten.",
        ["PASSWORD_TOO_SIMPLE"] = "Het wachtwoord is te eenvoudig: gebruik minstens vijf verschillende tekens.",
        ["PASSWORD_MISMATCH"] = "De twee wachtwoorden zijn niet gelijk.",
        ["PASSWORD_MISSING"] = "Geen wachtwoord ontvangen.",
        ["USER_EXISTS"] = "Dit account bestaat al.",
        ["USER_NOT_FOUND"] = "Dit account bestaat niet.",
        ["CONCURRENT_UPDATE"] = "Het account werd tegelijk gewijzigd; probeer het opnieuw.",
        ["MIGRATIONS_PENDING"] = "De database is niet bijgewerkt. Voer eerst --storage-action=migrate uit.",
        ["UNKNOWN_ACTION"] = "Onbekende actie. Gebruik create, set-password, set-role, disable, enable, unlock of list.",
    };

    public static async Task<bool> HandleAsync(WebApplication app, IConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        var action = configuration["account-action"];
        if (action is null) return false;
        var user = configuration["account-user"] ?? "";
        var role = configuration["account-role"] ?? "";
        try
        {
            var factory = app.Services.GetRequiredService<JobDbContextFactory>();
            await using (var db = await factory.CreateDbContextAsync(cancellationToken))
            {
                if ((await db.Database.GetPendingMigrationsAsync(cancellationToken)).Any())
                    throw new LocalAccountException("MIGRATIONS_PENDING");
            }
            var accounts = app.Services.GetRequiredService<LocalAccountService>();
            switch (action)
            {
                case "create":
                    await accounts.CreateAsync(user, role, ReadNewPassword(), cancellationToken);
                    Console.WriteLine($"Account '{LocalAccountService.NormalizeUserName(user)}' aangemaakt met rol {role}.");
                    break;
                case "set-password":
                    await accounts.SetPasswordAsync(user, ReadNewPassword(), cancellationToken);
                    Console.WriteLine("Wachtwoord gewijzigd; bestaande sessies van dit account zijn beëindigd.");
                    break;
                case "set-role":
                    await accounts.SetRoleAsync(user, role, cancellationToken);
                    Console.WriteLine($"Rol gewijzigd naar {role}; bestaande sessies van dit account zijn beëindigd.");
                    break;
                case "disable":
                    await accounts.SetDisabledAsync(user, true, cancellationToken);
                    Console.WriteLine("Account uitgeschakeld; bestaande sessies zijn beëindigd.");
                    break;
                case "enable":
                    await accounts.SetDisabledAsync(user, false, cancellationToken);
                    Console.WriteLine("Account ingeschakeld.");
                    break;
                case "unlock":
                    await accounts.UnlockAsync(user, cancellationToken);
                    Console.WriteLine("Blokkade na mislukte pogingen opgeheven.");
                    break;
                case "list":
                    var users = await accounts.ListAsync(cancellationToken);
                    if (users.Count == 0) Console.WriteLine("Er zijn nog geen accounts.");
                    foreach (var u in users)
                        Console.WriteLine($"{u.UserName}\t{u.Role}\t{(u.Disabled ? "uitgeschakeld" : "actief")}" +
                            (u.LockedUntil is { } until ? $"\tgeblokkeerd tot {until:u}" : ""));
                    break;
                default:
                    throw new LocalAccountException("UNKNOWN_ACTION");
            }
        }
        catch (LocalAccountException ex)
        {
            Console.Error.WriteLine(Messages.GetValueOrDefault(ex.Code, ex.Code));
            Environment.ExitCode = 1;
        }
        return true;
    }

    private static string ReadNewPassword()
    {
        if (Console.IsInputRedirected)
            return PasswordFromRedirectedInput(Console.OpenStandardInput()) ?? throw new LocalAccountException("PASSWORD_MISSING");
        var first = ReadHidden("Nieuw wachtwoord: ");
        var second = ReadHidden("Herhaal wachtwoord: ");
        if (first != second) throw new LocalAccountException("PASSWORD_MISMATCH");
        if (first.Length == 0) throw new LocalAccountException("PASSWORD_MISSING");
        return first;
    }

    /// <summary>
    /// Eerste regel van omgeleide invoer als wachtwoord, altijd als UTF-8 gelezen (niet met de
    /// console-codepagina). Windows PowerShell 5.1 zet bij een pipe naar een programma een
    /// byte-order-mark vooraan; die hoort niet bij het wachtwoord en zou anders een account
    /// opleveren waarmee niemand kan aanmelden.
    /// </summary>
    public static string? PasswordFromRedirectedInput(Stream input)
    {
        using var reader = new StreamReader(input, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
        var password = reader.ReadLine()?.TrimStart('﻿');
        return string.IsNullOrEmpty(password) ? null : password;
    }

    private static string ReadHidden(string prompt)
    {
        Console.Write(prompt);
        var text = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace) { if (text.Length > 0) text.Length--; continue; }
            if (!char.IsControl(key.KeyChar)) text.Append(key.KeyChar);
        }
        Console.WriteLine();
        return text.ToString();
    }
}

using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace NetUnify.Api.Http;

public sealed record ApiCursorState(string Scope, string Actor, string Context,
    long At, string Id, long ExpiresAt);

public sealed class ApiCursor(IDataProtectionProvider provider, TimeProvider clock)
{
    private readonly IDataProtector _protector = provider.CreateProtector("NetUnify.Api.Cursor.v1");

    public ApiCursorState? Read(string? token, string scope, string actor, string context)
    {
        if (token is null) return null;
        if (token.Length is < 1 or > 4096) throw Invalid();
        try
        {
            var value = JsonSerializer.Deserialize<ApiCursorState>(_protector.Unprotect(token));
            if (value is null || value.Scope != scope || value.Actor != actor || value.Context != context
                || value.ExpiresAt <= clock.GetUtcNow().UtcTicks || value.At < 0
                || !Guid.TryParseExact(value.Id, "D", out _))
                throw Invalid();
            return value;
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException)
        { throw Invalid(); }
    }

    public string Write(string scope, string actor, string context, long at, Guid id, ApiCursorState? previous) =>
        _protector.Protect(JsonSerializer.Serialize(new ApiCursorState(scope, actor, context,
            at, id.ToString("D").ToLowerInvariant(),
            previous?.ExpiresAt ?? clock.GetUtcNow().AddMinutes(30).UtcTicks)));

    private static ApiException Invalid() => new(400, "INVALID_CURSOR");
}

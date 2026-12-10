using System.Collections.Concurrent;
using System.Text.Json;
using ForPost.Configuration;

namespace ForPost.Security;

/// <summary>
/// Optional Google OAuth bearer check for the MCP surface. A token passes only
/// if Google's tokeninfo accepts it, its audience is our client id (a token
/// minted for another app cannot be replayed here), and its verified email is
/// on the allow list (exact address or "@domain"). Positive results are cached
/// briefly, never beyond the token's own expiry. Never throws: any doubt means
/// null.
/// </summary>
public sealed class GoogleTokenVerifier(
    ForPostSettings settings,
    HttpClient http,
    TimeProvider clock
)
{
    public const string TokenInfoUrl =
        "https://oauth2.googleapis.com/tokeninfo";
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<
        string,
        (DateTimeOffset Expiry, string Email)
    > _cache = new();

    public bool Enabled => settings.OAuthEnabled;

    public async Task<string?> VerifyAsync(string? token)
    {
        if (string.IsNullOrEmpty(token) || !Enabled)
            return null;
        var now = clock.GetUtcNow();
        if (FromCache(token, now) is { } cached)
            return cached;

        var info = await FetchTokenInfoAsync(token);
        if (info is null || Accept(info.Value) is not { } email)
            return null;

        _cache[token] = (CacheUntil(info.Value, now), email);
        return email;
    }

    internal string? Accept(JsonElement info)
    {
        if (Read(info, "aud") != settings.OAuthClientId)
            return null;
        if (
            !string.Equals(
                Read(info, "email_verified"),
                "true",
                StringComparison.OrdinalIgnoreCase
            )
        )
            return null;
        var email = Read(info, "email");
        return email is not null && IsAllowed(email) ? email : null;
    }

    internal bool IsAllowed(string email)
    {
        var normalized = email.ToLowerInvariant();
        return settings.OAuthAllowedEmails.Any(rule =>
            rule.StartsWith('@')
                ? normalized.EndsWith(rule, StringComparison.Ordinal)
                : normalized == rule
        );
    }

    private string? FromCache(string token, DateTimeOffset now)
    {
        if (!_cache.TryGetValue(token, out var entry))
            return null;
        if (now < entry.Expiry)
            return entry.Email;
        _cache.TryRemove(token, out _);
        return null;
    }

    private async Task<JsonElement?> FetchTokenInfoAsync(string token)
    {
        try
        {
            using var response = await http.GetAsync(
                $"{TokenInfoUrl}?access_token={Uri.EscapeDataString(token)}"
            );
            if (!response.IsSuccessStatusCode)
                return null;
            using var doc = JsonDocument.Parse(
                await response.Content.ReadAsStringAsync()
            );
            return doc.RootElement.Clone();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static DateTimeOffset CacheUntil(
        JsonElement info,
        DateTimeOffset now
    )
    {
        var ceiling = now + CacheTtl;
        if (!long.TryParse(Read(info, "exp"), out var exp) || exp <= 0)
            return ceiling;
        var expiry = DateTimeOffset.FromUnixTimeSeconds(exp);
        return expiry < ceiling ? expiry : ceiling;
    }

    private static string? Read(JsonElement info, string name)
    {
        if (!info.TryGetProperty(name, out var value))
            return null;
        return value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : value.GetRawText();
    }
}

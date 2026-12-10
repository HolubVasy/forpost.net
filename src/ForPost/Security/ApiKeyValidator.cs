using System.Security.Cryptography;
using System.Text;
using ForPost.Configuration;

namespace ForPost.Security;

/// <summary>
/// Static API key check, constant-time so the comparison leaks no timing
/// signal.
/// </summary>
public sealed class ApiKeyValidator(ForPostSettings settings)
{
    public const string HeaderName = "X-API-Key";

    public bool IsConfigured => settings.ApiKey.Length > 0;

    public bool IsValid(string? provided) =>
        IsConfigured
        && provided is not null
        && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(provided),
            Encoding.UTF8.GetBytes(settings.ApiKey)
        );
}

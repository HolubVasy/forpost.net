using ForPost.Configuration;
using ForPost.Logging;

namespace ForPost.Security;

/// <summary>
/// Guards /mcp: a static X-API-Key or (when OAuth is on) a verified Google
/// bearer, then the rate limit. With MCP_REQUIRE_OAUTH the key is not accepted
/// here, so a leaked key cannot drive the MCP tunnel; it still guards the REST
/// surface.
/// </summary>
public sealed class McpAuthGuard(
    RequestDelegate next,
    ForPostSettings settings,
    ApiKeyValidator keys,
    GoogleTokenVerifier google,
    RateLimiter limiter,
    AppLog log
)
{
    public const string McpPath = "/mcp";

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments(McpPath))
        {
            await next(context);
            return;
        }
        if (!await IsAuthenticatedAsync(context.Request))
        {
            await RejectUnauthenticatedAsync(context);
            return;
        }
        if (!limiter.TryAcquire())
        {
            await RejectRateLimitedAsync(context);
            return;
        }
        await next(context);
    }

    private Task RejectUnauthenticatedAsync(HttpContext context)
    {
        log.Warning("MCP request rejected: missing/invalid credentials");
        AddChallenge(context.Response);
        return WriteErrorAsync(
            context,
            StatusCodes.Status401Unauthorized,
            "Missing or invalid credentials"
        );
    }

    private static Task RejectRateLimitedAsync(HttpContext context) =>
        WriteErrorAsync(
            context,
            StatusCodes.Status429TooManyRequests,
            "Rate limit exceeded"
        );

    private async Task<bool> IsAuthenticatedAsync(HttpRequest request)
    {
        var keyAccepted = !(settings.McpRequireOAuth && google.Enabled);
        if (
            keyAccepted
            && keys.IsValid(
                request.Headers[ApiKeyValidator.HeaderName].FirstOrDefault()
            )
        )
            return true;
        return google.Enabled
            && await google.VerifyAsync(BearerToken(request)) is not null;
    }

    private static string? BearerToken(HttpRequest request)
    {
        var header = request.Headers.Authorization.FirstOrDefault() ?? "";
        return header.StartsWith("bearer ", StringComparison.OrdinalIgnoreCase)
            ? header[7..].Trim()
            : null;
    }

    /// <summary>
    /// On 401, point an MCP client at the protected-resource metadata (RFC
    /// 9728).
    /// </summary>
    private void AddChallenge(HttpResponse response)
    {
        if (!google.Enabled)
            return;
        var metadata =
            $"{settings.PublicUrl}/.well-known/oauth-protected-resource";
        response.Headers.WWWAuthenticate =
            $"Bearer resource_metadata=\"{metadata}\"";
    }

    private static Task WriteErrorAsync(
        HttpContext context,
        int status,
        string message
    )
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new { error = message });
    }
}

using ForPost.Configuration;

namespace ForPost.Rest;

/// <summary>
/// RFC 9728 protected-resource metadata, served at the domain root (where the
/// 401 WWW-Authenticate points), advertising Google as the authorization
/// server. Mapped only when OAuth is enabled.
/// </summary>
public static class OAuthMetadata
{
    public static void MapOAuthMetadata(
        this IEndpointRouteBuilder app,
        ForPostSettings settings
    )
    {
        if (!settings.OAuthEnabled)
            return;
        var metadata = Metadata(settings);
        app.MapGet(
            "/.well-known/oauth-protected-resource",
            () => Results.Ok(metadata)
        );
        app.MapGet(
            "/.well-known/oauth-protected-resource/mcp",
            () => Results.Ok(metadata)
        );
    }

    private static object Metadata(ForPostSettings settings) =>
        new
        {
            resource = settings.PublicUrl + "/mcp",
            authorization_servers = new[] { "https://accounts.google.com" },
            scopes_supported = new[] { "openid", "email", "profile" },
            bearer_methods_supported = new[] { "header" },
        };
}

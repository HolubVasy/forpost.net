namespace ForPost.Commands;

/// <summary>
/// Secrets scoping for child processes. API_KEY is the whole auth boundary and
/// no child ever needs it. Every git token is stripped; the one matching the
/// requested scope is re-exposed as both GITHUB_TOKEN and GH_TOKEN.
/// </summary>
public static class ChildEnvironment
{
    private static readonly string[] StrippedKeys =
    [
        "API_KEY",
        "GITHUB_TOKEN",
        "GH_TOKEN",
        "GITHUB_WORK_TOKEN",
    ];

    public static void Apply(
        IDictionary<string, string?> target,
        TokenScope scope
    ) => Apply(target, scope, Environment.GetEnvironmentVariable);

    internal static void Apply(
        IDictionary<string, string?> target,
        TokenScope scope,
        Func<string, string?> source
    )
    {
        foreach (var key in StrippedKeys)
            target.Remove(key);

        var token = SourceKey(scope) is { } sourceKey
            ? source(sourceKey)
            : null;
        if (string.IsNullOrEmpty(token))
            return;

        target["GITHUB_TOKEN"] = token;
        target["GH_TOKEN"] = token;
    }

    private static string? SourceKey(TokenScope scope) =>
        scope switch
        {
            TokenScope.Personal => "GITHUB_TOKEN",
            TokenScope.Work => "GITHUB_WORK_TOKEN",
            _ => null,
        };
}

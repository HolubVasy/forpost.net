namespace ForPost.Commands;

/// <summary>Which git token a child process may see.</summary>
public enum TokenScope
{
    None,
    Personal,
    Work,
}

/// <summary>
/// How a command runs. read-only and whitelist run restricted (as the
/// unprivileged user, so they cannot read the app env or the docker socket);
/// full-access runs as the app user. Token scope: read-only gets none,
/// whitelist the work token (only read commands there), full-access the
/// personal token.
/// </summary>
public sealed record Privilege(bool Restricted, TokenScope Token)
{
    /// <summary>
    /// Fixed internal probes (diagnostics, container status): app user, no
    /// token.
    /// </summary>
    public static readonly Privilege Internal = new(false, TokenScope.None);

    public static Privilege For(Mode mode) =>
        mode switch
        {
            Mode.FullAccess => new(false, TokenScope.Personal),
            Mode.Whitelist => new(true, TokenScope.Work),
            _ => new(true, TokenScope.None),
        };
}

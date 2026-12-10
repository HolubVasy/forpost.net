using System.Buffers;
using ForPost.Common;
using ForPost.Configuration;

namespace ForPost.Commands;

/// <summary>
/// Decides whether a command may run in a given mode. An allowlist, not a
/// denylist: read-only knows a fixed set of inspection commands, whitelist
/// reads whitelist.config on every call (editable without a restart, fails
/// closed when empty). It is protection from self, not a sandbox: an allowed
/// command's own flags are not inspected.
/// </summary>
public sealed class CommandPolicy(ForPostSettings settings)
{
    // docker, env, find are deliberately absent: the socket is root-equivalent,
    // env and docker inspect leak secrets, find -delete/-exec is destructive.
    private static readonly string[] ReadOnlyPrefixes =
    [
        "cat",
        "df",
        "echo",
        "git branch",
        "git diff",
        "git log",
        "git show",
        "git status",
        "head",
        "hostname",
        "id",
        "ls",
        "ps",
        "pwd",
        "tail",
        "uname",
        "uptime",
        "wc",
        "which",
        "who",
        "whoami",
    ];

    private static readonly SearchValues<char> ShellMetachars =
        SearchValues.Create(";|&`$()<>\n\r");

    private const string MetacharsMessage =
        "Shell metacharacters (; | & ` $ ( ) < >) are not allowed "
        + "in read-only/whitelist mode - use full-access "
        + "for chaining/pipes";

    /// <summary>
    /// Returns null when allowed, otherwise the reason as a 403 error.
    /// </summary>
    public Error? Validate(string command, Mode mode)
    {
        var trimmed = command.Trim();
        if (trimmed.Length == 0)
            return Denied("Empty command");
        if (mode == Mode.FullAccess)
            return null;
        if (trimmed.AsSpan().ContainsAny(ShellMetachars))
            return Denied(MetacharsMessage);
        return mode == Mode.ReadOnly
            ? CheckReadOnly(trimmed)
            : CheckWhitelist(trimmed);
    }

    private static Error? CheckReadOnly(string command) =>
        MatchesPrefix(command, ReadOnlyPrefixes)
            ? null
            : Denied(
                $"Command not allowed in read-only mode: {FirstToken(command)}"
            );

    private Error? CheckWhitelist(string command)
    {
        var whitelist = LoadWhitelist();
        if (whitelist.Count == 0)
            return Denied("Whitelist is empty or missing - fail closed");
        return MatchesPrefix(command, whitelist)
            ? null
            : Denied($"Command not in whitelist: {FirstToken(command)}");
    }

    /// <summary>
    /// Token-boundary match: "ps" allows "ps aux" but not "psql".
    /// </summary>
    internal static bool MatchesPrefix(
        string command,
        IEnumerable<string> prefixes
    ) =>
        prefixes
            .Select(prefix => prefix.TrimEnd())
            .Any(prefix =>
                command == prefix
                || command.StartsWith(prefix + " ", StringComparison.Ordinal)
            );

    private IReadOnlyList<string> LoadWhitelist()
    {
        if (!File.Exists(settings.WhitelistPath))
            return [];
        return File.ReadAllLines(settings.WhitelistPath)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .ToList();
    }

    private static string FirstToken(string command) =>
        command.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries)[
            0
        ];

    private static Error Denied(string reason) => new(403, reason);
}

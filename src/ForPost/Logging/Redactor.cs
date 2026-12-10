using System.Text.RegularExpressions;

namespace ForPost.Logging;

/// <summary>
/// Masks well-known secret token shapes before they reach a log or a report.
/// </summary>
public static class Redactor
{
    private const string Mask = "***REDACTED***";

    private static readonly Regex[] Patterns =
    [
        new(@"sk-or-v1-[A-Za-z0-9]{16,}", RegexOptions.Compiled),
        new(@"sk-[A-Za-z0-9_-]{16,}", RegexOptions.Compiled),
        new(@"ghp_[A-Za-z0-9]{16,}", RegexOptions.Compiled),
        new(@"gho_[A-Za-z0-9]{16,}", RegexOptions.Compiled),
        new(@"github_pat_[A-Za-z0-9_]{16,}", RegexOptions.Compiled),
        new(@"AKIA[0-9A-Z]{16}", RegexOptions.Compiled),
        new(@"(?i)(authorization:\s*bearer\s+)\S+", RegexOptions.Compiled),
        new(@"(?i)(x-api-key:\s*)\S+", RegexOptions.Compiled),
    ];

    public static string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return text ?? "";
        foreach (var pattern in Patterns)
            text = pattern.Replace(text, KeepPrefix);
        return text;
    }

    private static string KeepPrefix(Match match) =>
        match.Groups.Count > 1 ? match.Groups[1].Value + Mask : Mask;
}

using System.Text;
using System.Text.Json;

namespace ForPost.Health;

/// <summary>
/// Reads the tails of the logs so diagnostics can summarise them.
/// </summary>
public static class LogScan
{
    private const int TailBytes = 65536;

    public static RecentCommands ScanCommands(string auditPath)
    {
        var entries = TailLines(auditPath, 50)
            .Select(Parse)
            .OfType<JsonElement>()
            .ToList();
        var failed = entries
            .Where(entry => ExitCode(entry) is { } code and not 0)
            .ToList();
        var last = failed.Count == 0 ? null : Failure(failed[^1]);
        return new RecentCommands(entries.Count, failed.Count, last);
    }

    private static FailedCommand Failure(JsonElement entry) =>
        new(
            Text(entry, "command"),
            ExitCode(entry)!.Value,
            Text(entry, "timestamp")
        );

    public static string? LastAppIssue(string appLogPath)
    {
        var issue = TailLines(appLogPath, 100)
            .LastOrDefault(line =>
                line.Contains("WARNING") || line.Contains("ERROR")
            );
        return issue is null ? null : issue[..Math.Min(issue.Length, 200)];
    }

    internal static IReadOnlyList<string> TailLines(string path, int maxLines)
    {
        if (!File.Exists(path))
            return [];
        return ReadTail(path)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .TakeLast(maxLines)
            .ToList();
    }

    /// <summary>
    /// The last TailBytes of a file that may still be written.
    /// </summary>
    private static string ReadTail(string path)
    {
        using var file = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite
        );
        file.Seek(Math.Max(0, file.Length - TailBytes), SeekOrigin.Begin);
        var buffer = new byte[Math.Min(file.Length, TailBytes)];
        var read = file.ReadAtLeast(buffer, buffer.Length, false);
        return Encoding.UTF8.GetString(buffer, 0, read);
    }

    private static JsonElement? Parse(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            return doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static int? ExitCode(JsonElement entry) =>
        entry.TryGetProperty("exit_code", out var value)
        && value.ValueKind == JsonValueKind.Number
            ? value.GetInt32()
            : null;

    private static string? Text(JsonElement entry, string name) =>
        entry.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}

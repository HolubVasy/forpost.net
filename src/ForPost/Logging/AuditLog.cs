using System.Text.Json;
using System.Text.Json.Serialization;
using ForPost.Commands;
using ForPost.Configuration;

namespace ForPost.Logging;

/// <summary>
/// commands.jsonl, the audit trail of every executed command and file
/// operation. Secrets are redacted. The file self-trims: past MAX_LOG_BYTES the
/// oldest LOG_TRIM_FRACTION of lines is dropped, keeping one recent-heavy file.
/// </summary>
public sealed class AuditLog(ForPostSettings settings)
{
    private readonly Lock _lock = new();

    public string FilePath => Path.Combine(settings.LogsDir, "commands.jsonl");

    public void Command(
        string command,
        Mode mode,
        int exitCode,
        string stdout,
        string stderr
    ) =>
        Append(
            new CommandEntry(
                Now(),
                "execute_command",
                mode.ToWire(),
                Redactor.Redact(command),
                exitCode,
                Redactor.Redact(stdout),
                Redactor.Redact(stderr)
            )
        );

    public void FileOperation(
        string operation,
        string path,
        Mode mode,
        long? size = null
    ) => Append(new FileEntry(Now(), operation, mode.ToWire(), path, size));

    private void Append<T>(T entry)
    {
        lock (_lock)
        {
            Directory.CreateDirectory(settings.LogsDir);
            TrimIfOverBudget();
            File.AppendAllText(
                FilePath,
                JsonSerializer.Serialize(entry) + "\n"
            );
        }
    }

    private void TrimIfOverBudget()
    {
        var file = new FileInfo(FilePath);
        if (!file.Exists || file.Length <= settings.MaxLogBytes)
            return;
        var lines = File.ReadAllLines(FilePath);
        var drop = (int)(lines.Length * settings.LogTrimFraction);
        File.WriteAllLines(FilePath, lines.Skip(drop));
    }

    private static string Now() => DateTimeOffset.UtcNow.ToString("O");

    private sealed record CommandEntry(
        [property: JsonPropertyName("timestamp")] string Timestamp,
        [property: JsonPropertyName("operation")] string Operation,
        [property: JsonPropertyName("mode")] string Mode,
        [property: JsonPropertyName("command")] string Command,
        [property: JsonPropertyName("exit_code")] int ExitCode,
        [property: JsonPropertyName("stdout")] string Stdout,
        [property: JsonPropertyName("stderr")] string Stderr
    );

    private sealed record FileEntry(
        [property: JsonPropertyName("timestamp")] string Timestamp,
        [property: JsonPropertyName("operation")] string Operation,
        [property: JsonPropertyName("mode")] string Mode,
        [property: JsonPropertyName("path")] string Path,
        [property: JsonPropertyName("size")] long? Size
    );
}

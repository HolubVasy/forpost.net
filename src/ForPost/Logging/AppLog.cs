using System.Globalization;
using ForPost.Configuration;

namespace ForPost.Logging;

/// <summary>
/// app.log, ForPost's own operational log. Size-rotated: past MAX_LOG_BYTES the
/// file becomes app.log.1 (one backup kept). Line format matches the original,
/// so the diagnostics scan reads both.
/// </summary>
public sealed class AppLog(ForPostSettings settings)
{
    private readonly Lock _lock = new();

    public string FilePath => Path.Combine(settings.LogsDir, "app.log");

    public void Info(string message) => Write("INFO", message);

    public void Warning(string message) => Write("WARNING", message);

    public void Error(string message) => Write("ERROR", message);

    private void Write(string level, string message)
    {
        var stamp = DateTime.Now.ToString(
            "yyyy-MM-dd HH:mm:ss,fff",
            CultureInfo.InvariantCulture
        );
        lock (_lock)
        {
            Directory.CreateDirectory(settings.LogsDir);
            RotateIfNeeded();
            File.AppendAllText(FilePath, $"{stamp} [{level}] {message}\n");
        }
    }

    private void RotateIfNeeded()
    {
        var file = new FileInfo(FilePath);
        if (file.Exists && file.Length >= settings.MaxLogBytes)
            File.Move(FilePath, FilePath + ".1", overwrite: true);
    }
}

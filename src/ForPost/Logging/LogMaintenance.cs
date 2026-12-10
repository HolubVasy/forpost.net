using ForPost.Configuration;

namespace ForPost.Logging;

/// <summary>
/// Truncates the command and app logs and removes rotated backups (reset scope
/// "logs").
/// </summary>
public sealed class LogMaintenance(ForPostSettings settings)
{
    private static readonly string[] LogNames = ["commands.jsonl", "app.log"];

    public IReadOnlyList<string> Clear()
    {
        var cleared = new List<string>();
        if (!Directory.Exists(settings.LogsDir))
            return cleared;
        foreach (var name in LogNames)
        {
            if (TryTruncate(Path.Combine(settings.LogsDir, name)))
                cleared.Add(name);
            cleared.AddRange(RemoveBackups(name));
        }
        return cleared;
    }

    private IEnumerable<string> RemoveBackups(string name)
    {
        foreach (
            var backup in Directory
                .EnumerateFiles(settings.LogsDir, name + ".*")
                .ToList()
        )
        {
            if (TryDelete(backup))
                yield return Path.GetFileName(backup);
        }
    }

    private static bool TryTruncate(string path)
    {
        try
        {
            if (!File.Exists(path))
                return false;
            File.WriteAllText(path, "");
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }
}

using System.Globalization;

namespace ForPost.Health;

/// <summary>
/// System memory from /proc/meminfo: is the box out of memory?
/// </summary>
public static class MemInfo
{
    private const string MemInfoPath = "/proc/meminfo";

    public static SystemMemory Read()
    {
        if (!File.Exists(MemInfoPath))
            return new SystemMemory(null, null);
        var values = Parse(File.ReadAllLines(MemInfoPath));
        return new SystemMemory(
            Megabytes(values, "MemAvailable"),
            Megabytes(values, "MemTotal")
        );
    }

    internal static Dictionary<string, string> Parse(
        IEnumerable<string> lines
    ) =>
        lines
            .Select(line => line.Split(':', 2))
            .Where(parts => parts.Length == 2)
            .ToDictionary(parts => parts[0].Trim(), parts => parts[1].Trim());

    internal static double? Megabytes(
        IReadOnlyDictionary<string, string> values,
        string key
    )
    {
        if (!values.TryGetValue(key, out var raw))
            return null;
        var number = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault();
        return long.TryParse(
            number,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var kb
        )
            ? Math.Round(kb / 1024.0, 1)
            : null;
    }
}

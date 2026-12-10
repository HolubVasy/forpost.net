using System.Diagnostics;
using System.Runtime.InteropServices;
using ForPost.Commands;
using ForPost.Configuration;
using ForPost.Jobs;
using ForPost.Logging;

namespace ForPost.Health;

/// <summary>
/// One-call health snapshot from a fixed, safe set of probes (no caller input):
/// alive, memory, jobs running or stuck, writable dirs, tool versions, recent
/// failures. Read this instead of digging through the logs.
/// </summary>
public sealed class HealthProbe(
    ForPostSettings settings,
    CommandRunner commands,
    JobManager jobs,
    AuditLog audit,
    AppLog appLog
)
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(10);

    private static readonly (string Name, string Command)[] VersionProbes =
    [
        ("git", "git --version"),
        ("gh", "gh --version"),
        ("docker", "docker --version"),
    ];

    public async Task<DiagnosticsReport> SnapshotAsync()
    {
        var checks = await ChecksAsync();
        var snapshot = jobs.Snapshot();
        return new DiagnosticsReport(
            checks.Values.All(check => check.Ok) && snapshot.Zombies == 0,
            Math.Round(Uptime().TotalSeconds, 1),
            checks,
            new MemoryView(ProcessRssMb(), MemInfo.Read()),
            snapshot,
            Recent(),
            await VersionsAsync(),
            FileSize(audit.FilePath)
        );
    }

    private async Task<Dictionary<string, CheckResult>> ChecksAsync() =>
        new()
        {
            ["docker"] = await DockerCheckAsync(),
            ["workspace"] = WritableCheck(settings.WorkspaceRoot),
            ["logs"] = WritableCheck(settings.LogsDir),
        };

    private RecentView Recent() =>
        new(
            LogScan.ScanCommands(audit.FilePath),
            LogScan.LastAppIssue(appLog.FilePath)
        );

    private async Task<CheckResult> DockerCheckAsync()
    {
        var result = await commands.RunAsync(
            "docker version",
            ProbeTimeout,
            Privilege.Internal
        );
        var detail = (
            result.Stdout.Length > 0 ? result.Stdout : result.Stderr
        ).Trim();
        var firstLine = detail.Split('\n')[0];
        return new CheckResult(
            result.ExitCode == 0,
            Detail: firstLine[..Math.Min(firstLine.Length, 200)]
        );
    }

    private async Task<IReadOnlyDictionary<string, string?>> VersionsAsync()
    {
        var versions = new Dictionary<string, string?>();
        foreach (var (name, command) in VersionProbes)
            versions[name] = await FirstLineAsync(command);
        versions["dotnet"] = RuntimeInformation.FrameworkDescription;
        return versions;
    }

    private async Task<string?> FirstLineAsync(string command)
    {
        var result = await commands.RunAsync(
            command,
            ProbeTimeout,
            Privilege.Internal
        );
        var output = result.Stdout.Trim();
        return result.ExitCode == 0 && output.Length > 0
            ? output.Split('\n')[0]
            : null;
    }

    internal static CheckResult WritableCheck(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            var probe = Path.Combine(path, ".forpost_write_probe");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return new CheckResult(true, Path: path);
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException)
        {
            return new CheckResult(false, Path: path, Detail: ex.Message);
        }
    }

    private static TimeSpan Uptime() =>
        DateTime.Now - Process.GetCurrentProcess().StartTime;

    private static double ProcessRssMb() =>
        Math.Round(Environment.WorkingSet / 1024.0 / 1024.0, 1);

    private static long FileSize(string path) =>
        File.Exists(path) ? new FileInfo(path).Length : 0;
}

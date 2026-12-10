using ForPost.Application;
using ForPost.Commands;
using ForPost.Configuration;
using ForPost.Containers;
using ForPost.Files;
using ForPost.Health;
using ForPost.Jobs;
using ForPost.Logging;

namespace ForPost.Tests;

/// <summary>A throwaway workspace and logs directory per test.</summary>
public sealed class TempDirs : IDisposable
{
    public TempDirs()
    {
        Root = Path.Combine(
            Path.GetTempPath(),
            "forpost-tests-" + Guid.NewGuid().ToString("N")[..8]
        );
        Workspace = Path.Combine(Root, "workspace");
        Logs = Path.Combine(Root, "logs");
        Directory.CreateDirectory(Workspace);
        Directory.CreateDirectory(Logs);
    }

    public string Root { get; }

    public string Workspace { get; }

    public string Logs { get; }

    public ForPostSettings Settings(
        Func<ForPostSettings, ForPostSettings>? tweak = null
    )
    {
        var settings = new ForPostSettings
        {
            ApiKey = "test-key",
            WorkspaceRoot = Workspace,
            LogsDir = Logs,
            WhitelistPath = Path.Combine(Root, "whitelist.config"),
        };
        return tweak is null ? settings : tweak(settings);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException) { }
    }
}

/// <summary>
/// Builds the real object graph by hand, without the web host.
/// </summary>
public static class Graph
{
    public static ForPostService Service(ForPostSettings settings) =>
        Service(settings, out _);

    public static ForPostService Service(
        ForPostSettings settings, out JobManager jobs)
    {
        var runner = new ProcessRunner();
        var commands = new CommandRunner(settings, runner);
        jobs = new JobManager(settings, commands);
        var audit = new AuditLog(settings);
        return new ForPostService(
            settings,
            new CommandPolicy(settings),
            commands,
            jobs,
            new WorkspaceFiles(settings),
            audit,
            new LogMaintenance(settings),
            Health(settings, commands, jobs, audit),
            new ContainerInspector(runner)
        );
    }

    private static HealthProbe Health(
        ForPostSettings settings,
        CommandRunner commands,
        JobManager jobs,
        AuditLog audit
    ) => new(settings, commands, jobs, audit, new AppLog(settings));
}

/// <summary>A clock the test moves by hand.</summary>
public sealed class ManualClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

public static class Wait
{
    public static async Task<JobStatusView> UntilFinishedAsync(
        JobManager jobs,
        string jobId,
        TimeSpan limit
    )
    {
        var deadline = DateTime.UtcNow + limit;
        while (true)
        {
            var status = jobs.Status(jobId, 0).Value!;
            if (!status.Running || DateTime.UtcNow > deadline)
                return status;
            await Task.Delay(100);
        }
    }
}

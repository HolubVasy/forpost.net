using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using ForPost.Commands;
using ForPost.Common;
using ForPost.Logging;

namespace ForPost.Containers;

/// <summary>
/// Container health for an agent, the one tool here that is not in the Python
/// original. It runs a fixed set of docker commands with argv (no shell, no
/// caller input except a clamped number), never exposes environment variables,
/// and redacts secret shapes in log lines. Read-only by construction, so it is
/// safe to hand to an agent that must not get full-access.
/// </summary>
public sealed partial class ContainerInspector(ProcessRunner runner)
{
    public const int DefaultSinceHours = 168;
    private const int MaxSinceHours = 720;
    private const int LogTail = 1000;
    private const int KeptErrors = 5;
    private const int MaxLineLength = 300;
    private const int OutputCap = 1024 * 1024;
    private static readonly TimeSpan DockerTimeout = TimeSpan.FromSeconds(30);

    // Selected fields only: the template never touches .Config.Env.
    internal const string InspectTemplate =
        "{{.Name}}\t{{.Config.Image}}\t{{.State.Status}}"
        + "\t{{if .State.Health}}{{.State.Health.Status}}"
        + "{{else}}none{{end}}"
        + "\t{{.RestartCount}}\t{{.State.ExitCode}}"
        + "\t{{.State.StartedAt}}\t{{.State.FinishedAt}}";

    public async Task<Result<ContainerReport>> InspectAsync(int sinceHours)
    {
        var hours = Math.Clamp(sinceHours, 1, MaxSinceHours);
        var ids = await DockerAsync("ps", "-aq");
        if (ids.ExitCode != 0)
            return new Error(502, $"docker ps failed: {FirstLine(ids.Stderr)}");

        var containers = await DescribeAsync(Lines(ids.Stdout), hours);
        if (!containers.IsSuccess)
            return containers.Error!;
        return new ContainerReport(
            DateTimeOffset.UtcNow.ToString("O"),
            hours,
            Summarize(containers.Value!),
            containers.Value!
        );
    }

    private async Task<Result<IReadOnlyList<ContainerView>>> DescribeAsync(
        IReadOnlyList<string> ids,
        int hours
    )
    {
        if (ids.Count == 0)
            return Result<IReadOnlyList<ContainerView>>.Success([]);
        var inspect = await DockerAsync(
            ["inspect", "--format", InspectTemplate, .. ids]
        );
        if (inspect.ExitCode != 0)
            return new Error(
                502,
                $"docker inspect failed: {FirstLine(inspect.Stderr)}"
            );

        var views = await ViewsAsync(Lines(inspect.Stdout), hours);
        return Result<IReadOnlyList<ContainerView>>.Success(views);
    }

    private async Task<IReadOnlyList<ContainerView>> ViewsAsync(
        IReadOnlyList<string> inspectLines,
        int hours
    )
    {
        var views = new List<ContainerView>();
        foreach (var line in inspectLines)
        {
            if (ParseInspectLine(line) is { } view)
                views.Add(await WithLogErrorsAsync(view, hours));
        }
        return views
            .OrderBy(view => view.Name, StringComparer.Ordinal)
            .ToList();
    }

    private async Task<ContainerView> WithLogErrorsAsync(
        ContainerView view,
        int hours
    )
    {
        var logs = await DockerAsync(
            "logs",
            "--since",
            $"{hours}h",
            "--tail",
            LogTail.ToString(CultureInfo.InvariantCulture),
            view.Name
        );
        var errors = ErrorLines(logs.Stdout + "\n" + logs.Stderr);
        return view with
        {
            ErrorLines = errors.Count,
            RecentErrors = errors.TakeLast(KeptErrors).Select(Clean).ToList(),
        };
    }

    internal static ContainerView? ParseInspectLine(string line)
    {
        var fields = line.Split('\t');
        if (fields.Length < 8)
            return null;
        return new ContainerView(
            fields[0].TrimStart('/'),
            fields[1],
            fields[2],
            fields[3],
            Number(fields[4]),
            Number(fields[5]),
            fields[6],
            fields[7],
            0,
            []
        );
    }

    internal static IReadOnlyList<string> ErrorLines(string logs) =>
        Lines(logs).Where(line => ErrorPattern().IsMatch(line)).ToList();

    internal static ContainerSummary Summarize(
        IReadOnlyList<ContainerView> containers
    ) =>
        new(
            containers.Count,
            containers.Count(c => c.State == "running"),
            containers.Count(c => c.Health == "unhealthy"),
            containers.Count(c => c.RestartCount > 0),
            containers.Count(c => c.State == "exited" && c.ExitCode != 0),
            containers.Count(c => c.ErrorLines > 0)
        );

    private Task<ProcessOutput> DockerAsync(params string[] args)
    {
        var startInfo = new ProcessStartInfo("docker");
        foreach (var arg in args)
            startInfo.ArgumentList.Add(arg);
        ChildEnvironment.Apply(startInfo.Environment, TokenScope.None);
        return runner.RunAsync(startInfo, DockerTimeout, OutputCap);
    }

    internal static string Clean(string line)
    {
        var redacted = Redactor.Redact(AnsiEscape().Replace(line, "").Trim());
        return redacted.Length <= MaxLineLength
            ? redacted
            : redacted[..MaxLineLength] + "...";
    }

    private static IReadOnlyList<string> Lines(string text) =>
        text.Split(
            '\n',
            StringSplitOptions.TrimEntries
                | StringSplitOptions.RemoveEmptyEntries
        );

    private static string FirstLine(string text) =>
        Lines(text).FirstOrDefault() ?? "";

    private static int Number(string text) =>
        int.TryParse(
            text,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var n
        )
            ? n
            : 0;

    [GeneratedRegex(
        @"\b(error|exception|fatal|panic|critical|traceback)\b",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex ErrorPattern();

    [GeneratedRegex(@"\x1B\[[0-9;]*[A-Za-z]")]
    private static partial Regex AnsiEscape();
}

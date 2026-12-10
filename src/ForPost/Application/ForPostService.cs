using System.Text.Json.Serialization;
using ForPost.Commands;
using ForPost.Common;
using ForPost.Configuration;
using ForPost.Containers;
using ForPost.Files;
using ForPost.Health;
using ForPost.Jobs;
using ForPost.Logging;

namespace ForPost.Application;

public sealed record CommandView(
    [property: JsonPropertyName("stdout")] string Stdout,
    [property: JsonPropertyName("stderr")] string Stderr,
    [property: JsonPropertyName("exit_code")] int ExitCode,
    [property: JsonPropertyName("timed_out")] bool TimedOut
);

public sealed record ResetView(
    [property: JsonPropertyName("scope")] string Scope,
    [property:
        JsonPropertyName("jobs_cleared"),
        JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)
    ]
        int? JobsCleared = null,
    [property:
        JsonPropertyName("logs_cleared"),
        JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)
    ]
        IReadOnlyList<string>? LogsCleared = null,
    [property:
        JsonPropertyName("workspace_cleared"),
        JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)
    ]
        int? WorkspaceCleared = null
);

/// <summary>
/// The single place a request is orchestrated. REST endpoints and MCP tools are
/// thin adapters over these methods, so the two surfaces cannot drift: mode
/// checks, the read-only kill switch, timeout clamping and auditing live here
/// once.
/// </summary>
public sealed class ForPostService(
    ForPostSettings settings,
    CommandPolicy policy,
    CommandRunner commands,
    JobManager jobs,
    WorkspaceFiles files,
    AuditLog audit,
    LogMaintenance logs,
    HealthProbe health,
    ContainerInspector containers
)
{
    public const int DefaultTimeout = 300;
    public const int DefaultJobTimeout = 1800;

    private const string ReadOnlyLockedMessage =
        "ForPost is in read-only mode (READ_ONLY_MODE); full-access, "
        + "file writes and destructive reset are disabled";

    private static readonly string[] ResetScopes =
    [
        "jobs",
        "logs",
        "workspace",
        "all",
    ];

    public async Task<Result<CommandView>> RunCommandAsync(
        string command,
        Mode mode,
        int timeoutSeconds
    )
    {
        if (CheckAllowed(command, mode) is { } denied)
            return denied;
        var output = await commands.RunAsync(
            command,
            ClampTimeout(timeoutSeconds),
            Privilege.For(mode)
        );
        return Audited(command, mode, output);
    }

    private CommandView Audited(string command, Mode mode, ProcessOutput output)
    {
        audit.Command(
            command,
            mode,
            output.ExitCode,
            output.Stdout,
            output.Stderr
        );
        return new CommandView(
            output.Stdout,
            output.Stderr,
            output.ExitCode,
            output.TimedOut
        );
    }

    public Result<JobStartedView> StartJob(
        string command,
        Mode mode,
        int timeoutSeconds
    )
    {
        if (CheckAllowed(command, mode) is { } denied)
            return denied;
        var started = jobs.Start(
            command,
            ClampTimeout(timeoutSeconds),
            Privilege.For(mode)
        );
        if (!started.IsSuccess)
            return started.Error!;
        AuditJobStart(command, mode, started.Value!);
        return new JobStartedView(started.Value!, "running");
    }

    private void AuditJobStart(string command, Mode mode, string jobId) =>
        audit.Command(command, mode, 0, $"[async job started: {jobId}]", "");

    public Result<JobStatusView> GetJobStatus(string jobId, long offset) =>
        jobs.Status(jobId, offset);

    public Task<Result<JobKillView>> KillJobAsync(string jobId) =>
        jobs.KillAsync(jobId);

    public Result<WriteFileView> Write(
        string path,
        string content,
        FileEncoding encoding,
        Mode mode
    )
    {
        if (CheckFileMutation("write_file", mode) is { } denied)
            return denied;
        var written = files.Write(path, content, encoding);
        if (written.IsSuccess)
            audit.FileOperation(
                "write_file",
                written.Value!.Path,
                mode,
                written.Value.Size
            );
        return written;
    }

    public Result<ReadFileView> Read(
        string path,
        FileEncoding encoding,
        Mode mode,
        long offset,
        int? length
    )
    {
        var read = files.Read(path, encoding, offset, length);
        if (read.IsSuccess)
            audit.FileOperation(
                "read_file",
                read.Value!.Path,
                mode,
                read.Value.Size
            );
        return read;
    }

    public Result<DeleteFileView> Delete(string path, Mode mode)
    {
        if (CheckFileMutation("delete_file", mode) is { } denied)
            return denied;
        var deleted = files.Delete(path);
        if (deleted.IsSuccess)
            audit.FileOperation("delete_file", deleted.Value!.Path, mode);
        return deleted;
    }

    public async Task<Result<ResetView>> ResetAsync(string scope)
    {
        if (!ResetScopes.Contains(scope))
            return new Error(
                400,
                "scope must be one of: jobs, logs, workspace, all"
            );
        // jobs is a safety action (kill stuck jobs); wiping logs or workspace
        // is not.
        if (settings.ReadOnlyMode && scope != "jobs")
            return new Error(403, ReadOnlyLockedMessage);

        var all = scope == "all";
        return new ResetView(
            scope,
            all || scope == "jobs" ? await jobs.PurgeAsync() : null,
            all || scope == "logs" ? logs.Clear() : null,
            all || scope == "workspace" ? files.Clear() : null
        );
    }

    public Task<DiagnosticsReport> DiagnosticsAsync() => health.SnapshotAsync();

    public Task<Result<ContainerReport>> ContainerStatusAsync(int sinceHours) =>
        containers.InspectAsync(sinceHours);

    private Error? CheckAllowed(string command, Mode mode) =>
        settings.ReadOnlyMode && mode == Mode.FullAccess
            ? new Error(403, ReadOnlyLockedMessage)
            : policy.Validate(command, mode);

    /// <summary>
    /// Writes and deletes are full-access only: allowing them in whitelist plus
    /// a whitelisted "docker compose up" would let a crafted compose file
    /// escalate.
    /// </summary>
    private Error? CheckFileMutation(string operation, Mode mode)
    {
        if (settings.ReadOnlyMode)
            return new Error(403, ReadOnlyLockedMessage);
        return mode == Mode.FullAccess
            ? null
            : new Error(403, $"{operation} requires full-access mode");
    }

    private TimeSpan ClampTimeout(int requestedSeconds) =>
        TimeSpan.FromSeconds(
            Math.Clamp(
                requestedSeconds,
                1,
                Math.Max(1, settings.MaxTimeoutSeconds)
            )
        );
}

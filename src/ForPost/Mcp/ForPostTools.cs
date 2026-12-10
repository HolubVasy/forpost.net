using System.ComponentModel;
using ForPost.Application;
using ForPost.Commands;
using ForPost.Common;
using ForPost.Containers;
using ForPost.Files;
using ForPost.Health;
using ForPost.Jobs;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace ForPost.Mcp;

/// <summary>
/// The MCP surface. Each tool is a thin adapter over ForPostService (the same
/// layer the REST endpoints use); this class owns only tool names, schemas,
/// annotations, and turning a domain Error into an MCP tool error.
/// </summary>
[McpServerToolType]
public sealed class ForPostTools(ForPostService service)
{
    private const string ModeDescription =
        "One of \"read-only\", \"whitelist\", or \"full-access\".";

    [McpServerTool(
        Name = "execute_command",
        Title = "Execute shell command (sync)",
        ReadOnly = false,
        Destructive = true,
        Idempotent = false,
        OpenWorld = true
    )]
    [Description(
        "Run a shell command on the VPS and return its output. Returns stdout, "
            + "stderr, exit_code, and timed_out."
    )]
    public async Task<CommandView> ExecuteCommand(
        [Description("The shell command to run.")] string command,
        [Description(ModeDescription)] Mode mode,
        [Description(
            "Per-call timeout in seconds (default 300, clamped to the server "
                + "max). On timeout the process is killed and partial output "
                + "is returned with timed_out=true."
        )]
            int timeout = ForPostService.DefaultTimeout
    ) => Unwrap(await service.RunCommandAsync(command, mode, timeout));

    [McpServerTool(
        Name = "write_file_tool",
        Title = "Write file",
        ReadOnly = false,
        Destructive = true,
        Idempotent = true,
        OpenWorld = false
    )]
    [Description(
        "Write content to a file within the workspace. Returns the resolved "
            + "path and byte size written."
    )]
    public WriteFileView WriteFile(
        [Description("Destination path (relative to the workspace root).")]
            string path,
        [Description(
            "File content. Plain text, or base64 when encoding=\"base64\"."
        )]
            string content,
        [Description(
            "Must be \"full-access\" (writes are gated to avoid escalation)."
        )]
            Mode mode,
        [Description("\"text\" (default) or \"base64\" for binary files.")]
            FileEncoding encoding = FileEncoding.Text
    ) => Unwrap(service.Write(path, content, encoding, mode));

    [McpServerTool(
        Name = "read_file_tool",
        Title = "Read file",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false
    )]
    [Description(
        "Read a bounded slice of a file within the workspace. Allowed in all "
            + "modes. Reads at most `length` bytes (default: the server output "
            + "cap) from `offset`; paginate a large file by passing the "
            + "previous `next_offset`. Returns path, content, size (total), "
            + "offset, next_offset, truncated."
    )]
    public ReadFileView ReadFile(
        [Description("Path to read (relative to the workspace root).")]
            string path,
        [Description("Request mode (read_file is permitted in every mode).")]
            Mode mode,
        [Description("\"text\" (default) or \"base64\" for binary files.")]
            FileEncoding encoding = FileEncoding.Text,
        [Description("Byte offset to start reading from (default 0).")]
            long offset = 0,
        [Description("Max bytes to read (default/clamped to the server cap).")]
            int? length = null
    ) => Unwrap(service.Read(path, encoding, mode, offset, length));

    [McpServerTool(
        Name = "delete_file_tool",
        Title = "Delete file",
        ReadOnly = false,
        Destructive = true,
        Idempotent = true,
        OpenWorld = false
    )]
    [Description(
        "Delete a file within the workspace. Returns the resolved path deleted."
    )]
    public DeleteFileView DeleteFile(
        [Description("Path to delete (relative to the workspace root).")]
            string path,
        [Description("Must be \"full-access\" (deletes are gated).")] Mode mode
    ) => Unwrap(service.Delete(path, mode));

    [McpServerTool(
        Name = "run_async",
        Title = "Run command in background (async)",
        ReadOnly = false,
        Destructive = true,
        Idempotent = false,
        OpenWorld = true
    )]
    [Description(
        "Start a long-running command in the background and return a job_id at "
            + "once. Use this instead of execute_command for tasks that "
            + "outlive a single request (e.g. `docker build`). Follow progress "
            + "with job_status(job_id, offset); stop it with job_kill(job_id)."
    )]
    public JobStartedView RunAsync(
        [Description("The shell command to run.")] string command,
        [Description(ModeDescription)] Mode mode,
        [Description(
            "Max seconds before the job is auto-killed (default 1800)."
        )]
            int timeout = ForPostService.DefaultJobTimeout
    ) => Unwrap(service.StartJob(command, mode, timeout));

    [McpServerTool(
        Name = "job_status",
        Title = "Get background job status/output",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false
    )]
    [Description(
        "Get a background job's status and output produced since `offset`. "
            + "Poll this to follow a running job's output; `next_offset` is "
            + "where to resume next time (which also paginates a large "
            + "finished output)."
    )]
    public JobStatusView JobStatus(
        [Description("The id returned by run_async.")] string job_id,
        [Description("Byte offset to read the output log from (default 0).")]
            long offset = 0
    ) => Unwrap(service.GetJobStatus(job_id, offset));

    [McpServerTool(
        Name = "job_kill",
        Title = "Kill background job",
        ReadOnly = false,
        Destructive = true,
        Idempotent = true,
        OpenWorld = false
    )]
    [Description(
        "Terminate a running background job. Returns job_id and status."
    )]
    public async Task<JobKillView> JobKill(
        [Description("The id returned by run_async.")] string job_id
    ) => Unwrap(await service.KillJobAsync(job_id));

    [McpServerTool(
        Name = "diagnostics",
        Title = "Diagnostics / health snapshot",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false
    )]
    [Description(
        "One-call health image - read this instead of digging through logs. "
            + "Returns ok, uptime_seconds, checks (docker / workspace / logs "
            + "writable), memory, jobs (running / by-status / zombie count), "
            + "recent (last failures and the last app WARNING/ERROR), tool "
            + "versions, and commands_log_bytes."
    )]
    public Task<DiagnosticsReport> Diagnostics() => service.DiagnosticsAsync();

    [McpServerTool(
        Name = "container_status",
        Title = "Container status report",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false
    )]
    [Description(
        "Every docker container on the host: state, health, restart count, "
            + "exit code, and the last error lines of its log within the "
            + "window (secrets redacted), plus a summary. Fixed commands, no "
            + "environment variables exposed; safe for unattended agents."
    )]
    public async Task<ContainerReport> ContainerStatus(
        [Description(
            "Log window in hours (default 168 = one week, clamped to 1..720)."
        )]
            int since_hours = ContainerInspector.DefaultSinceHours
    ) => Unwrap(await service.ContainerStatusAsync(since_hours));

    [McpServerTool(
        Name = "reset",
        Title = "Reset ForPost state",
        ReadOnly = false,
        Destructive = true,
        Idempotent = true,
        OpenWorld = false
    )]
    [Description(
        "Reset ForPost's own state (never touches the host). Returns what was "
            + "cleared."
    )]
    public async Task<ResetView> Reset(
        [Description(
            "\"jobs\" - kill all running jobs + wipe job state and job logs; "
                + "\"logs\" - truncate command + app logs (and rotated "
                + "backups); \"workspace\" - delete everything under the "
                + "managed workspace; \"all\" - full cleanup."
        )]
            string scope = "jobs"
    ) => Unwrap(await service.ResetAsync(scope));

    private static T Unwrap<T>(Result<T> result) =>
        result.IsSuccess
            ? result.Value!
            : throw new McpException(result.Error!.Message);
}

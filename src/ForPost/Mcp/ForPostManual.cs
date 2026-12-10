namespace ForPost.Mcp;

/// <summary>
/// The server manual: Instructions go out in the MCP initialize result, so any
/// client (and the model) learns how ForPost works without out-of-band docs;
/// Reference is served as the forpost://manual resource.
/// </summary>
public static class ForPostManual
{
    public const string Instructions = """
        ForPost is a command-line tunnel into a VPS: call a tool, a shell
        command runs on the server, you get stdout/stderr/exit_code back. It
        executes and returns - no retries, no rollback; all reasoning is on the
        caller's side.

        MODES (per call, required):
        - read-only   : inspection only (ls, cat, git status...). Write commands
                        and shell metacharacters (; | & ` $ () <>) are rejected.
                        A guardrail.
        - whitelist   : only commands matching the server's whitelist.config;
                        shell metacharacters likewise rejected. A guardrail.
        - full-access : anything, executed immediately. No guardrail - use
                        consciously.

        SYNC vs ASYNC:
        - execute_command: run and wait for the result. Per-call `timeout`
          (default 300s, max 1800s); on timeout the process is killed and
          partial output returns with timed_out=true.
        - run_async / job_status / job_kill: for long tasks (docker build,
          deploys) that outlive one request. run_async returns a job_id
          immediately; poll job_status(job_id, offset) to follow output as it
          grows (offset also paginates); job_kill stops it.

        FILES: write_file / read_file / delete_file move bytes within the
        workspace (text or base64). read is allowed in any mode; write and
        delete require full-access (whitelist must not be able to plant files).

        HEALTH: diagnostics() returns a one-call snapshot (alive?, memory, jobs
        running/stuck, versions, recent failures) - read it instead of digging
        through logs. container_status(since_hours) reports every container's
        state, health, restarts and recent error lines, read-only and without
        any mode. reset(scope="jobs"|"logs"|"workspace"|"all") clears own state.

        LIMITS: output is capped (tail kept) to bound memory and context; every
        call is logged. Auth is a static X-API-Key header (or, when enabled, a
        Google-OIDC bearer), configured once in the connector.

        See the forpost://manual resource for a fuller reference.
        """;

    public const string Reference = """
        # ForPost - MCP tool reference

        A command-line tunnel into a VPS. Tools execute and return; no
        retries/rollback. This is the C# port of the Python original
        (github.com/HolubVasy/forpost).

        ## Modes (per call, required) | mode | allows | guardrail |
        |------|--------|-----------| | read-only | inspection only (ls, cat,
        git status, df, ps...) | writes + shell metacharacters `; | & \` $ ()
        <>` rejected | | whitelist | commands matching the server's
        whitelist.config | metacharacters likewise rejected | | full-access |
        anything, immediately | none - use consciously |

        Guardrails are "protection from self", not a sandbox: an allowed
        command's own dangerous flags (e.g. `find -delete`) are not neutered.

        ## Sync execution - execute_command(command, mode, timeout=300) Runs and
        waits. Returns `{stdout, stderr, exit_code, timed_out}`. Timeout in
        seconds (default 300, max 1800); on timeout the process is killed and
        partial output returns with `timed_out=true`. Output is capped (tail
        kept).

        ## Async jobs - for long tasks (docker build, deploys)
        - `run_async(command, mode, timeout=1800)` returns `{job_id,
          status:"running"}` immediately.
        - `job_status(job_id, offset=0)` returns `{status, running, exit_code,
          output, offset, next_offset, total_bytes, truncated}`. Poll it; pass
          the previous `next_offset` to follow new output (and to paginate).
        - `job_kill(job_id)` stops it. Job state is in-memory (lost on server
          restart); output logs persist on disk.

        ## Files - within the workspace
        - `write_file_tool(path, content, mode, encoding="text"|"base64")` -
          full-access only.
        - `read_file_tool(path, mode, encoding, offset=0, length=None)` - any
          mode. Reads are bounded (default = the output cap); paginate a big
          file by passing the previous `next_offset`.
        - `delete_file_tool(path, mode)` - full-access only. Paths are confined
          to the workspace (segment-wise check); traversal and symlink escape
          are rejected.

        ## Health
        - `diagnostics()` - one-call snapshot: `ok`, uptime, checks
          (docker/workspace/ logs), memory (process + system), jobs
          (running/stuck/zombies), recent failures, tool versions. Read this
          instead of the logs. Also `GET /diagnostics`.
        - `container_status(since_hours=168)` - every container: state, health,
          restart count, exit code and the last error lines of its log (secrets
          redacted). Fixed docker commands, no caller input, no environment
          variables: safe for agents.
        - `reset(scope="jobs"|"logs"|"workspace"|"all")` - clear own state: jobs
          (kill+wipe), logs (truncate command+app logs), workspace (delete
          scratch), or all.

        ## Auth & limits Static `X-API-Key` header (set once in the connector),
        or an optional Google-OIDC bearer on `/mcp` (verified audience +
        allow-listed email) when enabled. Rate limited; every call is logged.
        Prefer read-only/whitelist when you want a brake.
        """;
}

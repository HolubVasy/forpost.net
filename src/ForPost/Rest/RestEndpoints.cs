using ForPost.Application;
using ForPost.Commands;
using ForPost.Common;
using ForPost.Containers;
using ForPost.Files;
using ForPost.Security;

namespace ForPost.Rest;

public sealed class ExecuteRequest
{
    public required string Command { get; init; }
    public required Mode Mode { get; init; }
    public int Timeout { get; init; } = ForPostService.DefaultTimeout;
}

public sealed class WriteFileRequest
{
    public required string Path { get; init; }
    public required string Content { get; init; }
    public FileEncoding Encoding { get; init; } = FileEncoding.Text;
    public required Mode Mode { get; init; }
}

public sealed class ReadFileRequest
{
    public required string Path { get; init; }
    public FileEncoding Encoding { get; init; } = FileEncoding.Text;
    public required Mode Mode { get; init; }
    public long Offset { get; init; }
    public int? Length { get; init; }
}

public sealed class DeleteFileRequest
{
    public required string Path { get; init; }
    public required Mode Mode { get; init; }
}

public sealed class RunAsyncRequest
{
    public required string Command { get; init; }
    public required Mode Mode { get; init; }
    public int Timeout { get; init; } = ForPostService.DefaultJobTimeout;
}

public sealed class JobStatusRequest
{
    public required string JobId { get; init; }
    public long Offset { get; init; }
}

public sealed class JobKillRequest
{
    public required string JobId { get; init; }
}

public sealed class ResetRequest
{
    public string Scope { get; init; } = "jobs";
}

/// <summary>
/// The REST surface, same contract as the original: POST bodies in snake_case,
/// errors as {"detail": ...}. Actions are rate limited; queries and safety
/// actions (read, job status, job kill) are not, so a limit never blocks a
/// kill.
/// </summary>
public static class RestEndpoints
{
    public static void MapRestEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

        var api = app.MapGroup("").AddEndpointFilter<ApiKeyFilter>();
        var limited = api.MapGroup("").AddEndpointFilter<RateLimitFilter>();
        MapQueries(api);
        MapActions(limited);
        MapFileReads(api);
        MapSafetyActions(api);
    }

    /// <summary>Read-only reports: key required, no rate limit.</summary>
    private static void MapQueries(RouteGroupBuilder api)
    {
        api.MapGet(
            "/diagnostics",
            async (ForPostService s) => Results.Ok(await s.DiagnosticsAsync())
        );
        api.MapGet(
            "/container_status",
            async (ForPostService s, int? since_hours) =>
                ToHttp(
                    await s.ContainerStatusAsync(
                        since_hours ?? ContainerInspector.DefaultSinceHours
                    )
                )
        );
    }

    /// <summary>State-changing actions: key required, rate limited.</summary>
    private static void MapActions(RouteGroupBuilder limited)
    {
        MapCommandActions(limited);
        MapFileActions(limited);
    }

    private static void MapCommandActions(RouteGroupBuilder limited)
    {
        limited.MapPost(
            "/execute",
            async (ExecuteRequest r, ForPostService s) =>
                ToHttp(await s.RunCommandAsync(r.Command, r.Mode, r.Timeout))
        );
        limited.MapPost(
            "/run_async",
            (RunAsyncRequest r, ForPostService s) =>
                ToHttp(s.StartJob(r.Command, r.Mode, r.Timeout))
        );
    }

    private static void MapFileActions(RouteGroupBuilder limited)
    {
        limited.MapPost(
            "/write_file",
            (WriteFileRequest r, ForPostService s) =>
                ToHttp(s.Write(r.Path, r.Content, r.Encoding, r.Mode))
        );
        limited.MapPost(
            "/delete_file",
            (DeleteFileRequest r, ForPostService s) =>
                ToHttp(s.Delete(r.Path, r.Mode))
        );
    }

    private static void MapFileReads(RouteGroupBuilder api) =>
        api.MapPost(
            "/read_file",
            (ReadFileRequest r, ForPostService s) =>
                ToHttp(s.Read(r.Path, r.Encoding, r.Mode, r.Offset, r.Length))
        );

    /// <summary>
    /// Job status, kill and reset are never rate limited, so a limit can
    /// never block stopping a runaway job.
    /// </summary>
    private static void MapSafetyActions(RouteGroupBuilder api)
    {
        api.MapPost(
            "/job_status",
            (JobStatusRequest r, ForPostService s) =>
                ToHttp(s.GetJobStatus(r.JobId, r.Offset))
        );
        api.MapPost(
            "/job_kill",
            async (JobKillRequest r, ForPostService s) =>
                ToHttp(await s.KillJobAsync(r.JobId))
        );
        api.MapPost(
            "/reset",
            async (ResetRequest r, ForPostService s) =>
                ToHttp(await s.ResetAsync(r.Scope))
        );
    }

    private static IResult ToHttp<T>(Result<T> result) =>
        result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Json(
                new { detail = result.Error!.Message },
                statusCode: result.Error.Code
            );
}

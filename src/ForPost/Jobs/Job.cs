namespace ForPost.Jobs;

public enum JobState
{
    Running,
    Done,
    Timeout,
    Killed,
    Error,
}

public static class JobStateExtensions
{
    public static string ToWire(this JobState state) =>
        state.ToString().ToLowerInvariant();
}

/// <summary>
/// A background command. State lives in memory; output lives in its own log
/// file.
/// </summary>
public sealed class Job
{
    public required string Id { get; init; }

    public required string Command { get; init; }

    public required string LogPath { get; init; }

    public JobState Status { get; private set; } = JobState.Running;

    public int? ExitCode { get; private set; }

    public bool Truncated { get; set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    public void Finish(JobState status, int? exitCode)
    {
        Status = status;
        ExitCode = exitCode;
        FinishedAt = DateTimeOffset.UtcNow;
    }

    public void MarkKilled() => Status = JobState.Killed;
}

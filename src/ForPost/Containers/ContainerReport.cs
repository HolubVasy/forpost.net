using System.Text.Json.Serialization;

namespace ForPost.Containers;

public sealed record ContainerReport(
    [property: JsonPropertyName("generated_at")] string GeneratedAt,
    [property: JsonPropertyName("since_hours")] int SinceHours,
    [property: JsonPropertyName("summary")] ContainerSummary Summary,
    [property: JsonPropertyName("containers")]
        IReadOnlyList<ContainerView> Containers
);

public sealed record ContainerSummary(
    [property: JsonPropertyName("total")] int Total,
    [property: JsonPropertyName("running")] int Running,
    [property: JsonPropertyName("unhealthy")] int Unhealthy,
    [property: JsonPropertyName("restarted")] int Restarted,
    [property: JsonPropertyName("exited_with_error")] int ExitedWithError,
    [property: JsonPropertyName("with_log_errors")] int WithLogErrors
);

public sealed record ContainerView(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("image")] string Image,
    [property: JsonPropertyName("state")] string State,
    [property: JsonPropertyName("health")] string Health,
    [property: JsonPropertyName("restart_count")] int RestartCount,
    [property: JsonPropertyName("exit_code")] int ExitCode,
    [property: JsonPropertyName("started_at")] string StartedAt,
    [property: JsonPropertyName("finished_at")] string FinishedAt,
    [property: JsonPropertyName("error_lines")] int ErrorLines,
    [property: JsonPropertyName("recent_errors")]
        IReadOnlyList<string> RecentErrors
);

using System.Text.Json.Serialization;

namespace ForPost.Jobs;

public sealed record JobStartedView(
    [property: JsonPropertyName("job_id")] string JobId,
    [property: JsonPropertyName("status")] string Status
);

public sealed record JobStatusView(
    [property: JsonPropertyName("job_id")] string JobId,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("running")] bool Running,
    [property:
        JsonPropertyName("exit_code"),
        JsonIgnore(Condition = JsonIgnoreCondition.Never)
    ]
        int? ExitCode,
    [property: JsonPropertyName("output")] string Output,
    [property: JsonPropertyName("offset")] long Offset,
    [property: JsonPropertyName("next_offset")] long NextOffset,
    [property: JsonPropertyName("total_bytes")] long TotalBytes,
    [property: JsonPropertyName("truncated")] bool Truncated
);

public sealed record JobKillView(
    [property: JsonPropertyName("job_id")] string JobId,
    [property: JsonPropertyName("status")] string Status
);

public sealed record JobsSnapshot(
    [property: JsonPropertyName("total")] int Total,
    [property: JsonPropertyName("running")] int Running,
    [property: JsonPropertyName("by_status")]
        IReadOnlyDictionary<string, int> ByStatus,
    [property: JsonPropertyName("zombies")] int Zombies
);

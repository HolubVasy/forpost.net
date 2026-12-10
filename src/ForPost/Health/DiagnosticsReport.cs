using System.Text.Json.Serialization;
using ForPost.Jobs;

namespace ForPost.Health;

public sealed record DiagnosticsReport(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("uptime_seconds")] double UptimeSeconds,
    [property: JsonPropertyName("checks")]
        IReadOnlyDictionary<string, CheckResult> Checks,
    [property: JsonPropertyName("memory")] MemoryView Memory,
    [property: JsonPropertyName("jobs")] JobsSnapshot Jobs,
    [property: JsonPropertyName("recent")] RecentView Recent,
    [property: JsonPropertyName("versions")]
        IReadOnlyDictionary<string, string?> Versions,
    [property: JsonPropertyName("commands_log_bytes")] long CommandsLogBytes
);

public sealed record CheckResult(
    [property: JsonPropertyName("ok")] bool Ok,
    [property:
        JsonPropertyName("path"),
        JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)
    ]
        string? Path = null,
    [property:
        JsonPropertyName("detail"),
        JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)
    ]
        string? Detail = null
);

public sealed record MemoryView(
    [property:
        JsonPropertyName("process_rss_mb"),
        JsonIgnore(Condition = JsonIgnoreCondition.Never)
    ]
        double? ProcessRssMb,
    [property: JsonPropertyName("system")] SystemMemory System
);

public sealed record SystemMemory(
    [property:
        JsonPropertyName("available_mb"),
        JsonIgnore(Condition = JsonIgnoreCondition.Never)
    ]
        double? AvailableMb,
    [property:
        JsonPropertyName("total_mb"),
        JsonIgnore(Condition = JsonIgnoreCondition.Never)
    ]
        double? TotalMb
);

public sealed record RecentView(
    [property: JsonPropertyName("commands")] RecentCommands Commands,
    [property:
        JsonPropertyName("last_app_issue"),
        JsonIgnore(Condition = JsonIgnoreCondition.Never)
    ]
        string? LastAppIssue
);

public sealed record RecentCommands(
    [property: JsonPropertyName("scanned")] int Scanned,
    [property: JsonPropertyName("failures")] int Failures,
    [property:
        JsonPropertyName("last_failure"),
        JsonIgnore(Condition = JsonIgnoreCondition.Never)
    ]
        FailedCommand? LastFailure
);

public sealed record FailedCommand(
    [property:
        JsonPropertyName("command"),
        JsonIgnore(Condition = JsonIgnoreCondition.Never)
    ]
        string? Command,
    [property:
        JsonPropertyName("exit_code"),
        JsonIgnore(Condition = JsonIgnoreCondition.Never)
    ]
        int? ExitCode,
    [property:
        JsonPropertyName("timestamp"),
        JsonIgnore(Condition = JsonIgnoreCondition.Never)
    ]
        string? Timestamp
);

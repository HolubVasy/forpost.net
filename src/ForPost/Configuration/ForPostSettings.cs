using System.Globalization;

namespace ForPost.Configuration;

/// <summary>
/// All runtime settings, read once from configuration (environment variables
/// keep the same names as the Python original, so one .env serves both).
/// </summary>
public sealed record ForPostSettings
{
    private const string DefaultWorkspace = "/home/forpost/workspace";
    private const string DefaultPublicUrl = "https://forpost.poly-mind.net";
    private const long MiB = 1024 * 1024;

    public string ApiKey { get; init; } = "";
    public string WorkspaceRoot { get; init; } = DefaultWorkspace;
    public string LogsDir { get; init; } = "logs";
    public string WhitelistPath { get; init; } = "whitelist.config";
    public string RestrictedCommandUser { get; init; } = "";
    public bool ReadOnlyMode { get; init; }
    public int RateLimitPerMinute { get; init; } = 120;
    public int MaxTimeoutSeconds { get; init; } = 1800;
    public int MaxOutputChars { get; init; } = 100_000;
    public int MaxConcurrentJobs { get; init; } = 5;
    public long MaxJobLogBytes { get; init; } = 50 * MiB;
    public int JobRetentionSeconds { get; init; } = 3600;
    public long MaxLogBytes { get; init; } = 10 * MiB;
    public double LogTrimFraction { get; init; } = 0.2;
    public bool OAuthEnabled { get; init; }
    public string OAuthClientId { get; init; } = "";
    public IReadOnlyList<string> OAuthAllowedEmails { get; init; } = [];
    public bool McpRequireOAuth { get; init; }
    public string PublicUrl { get; init; } = DefaultPublicUrl;

    public string JobsDir => Path.Combine(LogsDir, "jobs");

    public static ForPostSettings FromConfiguration(IConfiguration config) =>
        WithAuth(WithLimits(Basics(config), config), config);

    private static ForPostSettings Basics(IConfiguration config) =>
        new()
        {
            ApiKey = Text(config, "API_KEY", ""),
            WorkspaceRoot = Text(config, "WORKSPACE_ROOT", DefaultWorkspace),
            LogsDir = Text(config, "LOGS_DIR", "logs"),
            WhitelistPath = Text(config, "WHITELIST_PATH", "whitelist.config"),
            RestrictedCommandUser =
                Text(config, "RESTRICTED_COMMAND_USER", "").Trim(),
            ReadOnlyMode = Flag(config, "READ_ONLY_MODE"),
        };

    private static ForPostSettings WithLimits(
        ForPostSettings settings,
        IConfiguration config
    ) =>
        settings with
        {
            RateLimitPerMinute = Number(config, "RATE_LIMIT_PER_MINUTE", 120),
            MaxTimeoutSeconds = Number(config, "MAX_TIMEOUT_SECONDS", 1800),
            MaxOutputChars = Number(config, "MAX_OUTPUT_CHARS", 100_000),
            MaxConcurrentJobs = Number(config, "MAX_CONCURRENT_JOBS", 5),
            MaxJobLogBytes = LongNumber(config, "MAX_JOB_LOG_BYTES", 50 * MiB),
            JobRetentionSeconds = Number(config, "JOB_RETENTION_SECONDS", 3600),
            MaxLogBytes = LongNumber(config, "MAX_LOG_BYTES", 10 * MiB),
            LogTrimFraction = Fraction(config, "LOG_TRIM_FRACTION", 0.2),
        };

    private static ForPostSettings WithAuth(
        ForPostSettings settings,
        IConfiguration config
    ) =>
        settings with
        {
            OAuthEnabled = Flag(config, "OAUTH_ENABLED"),
            OAuthClientId = Text(config, "OAUTH_CLIENT_ID", "").Trim(),
            OAuthAllowedEmails = EmailRules(config),
            McpRequireOAuth = Flag(config, "MCP_REQUIRE_OAUTH"),
            PublicUrl = Text(config, "PUBLIC_URL", DefaultPublicUrl)
                .TrimEnd('/'),
        };

    private static string Text(
        IConfiguration config,
        string key,
        string fallback
    ) => config[key] is { Length: > 0 } value ? value : fallback;

    private static bool Flag(IConfiguration config, string key) =>
        (config[key] ?? "").Trim().ToLowerInvariant() is "1" or "true" or "yes";

    private static int Number(
        IConfiguration config,
        string key,
        int fallback
    ) =>
        int.TryParse(
            config[key],
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var n
        )
            ? n
            : fallback;

    private static long LongNumber(
        IConfiguration config,
        string key,
        long fallback
    ) =>
        long.TryParse(
            config[key],
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var n
        )
            ? n
            : fallback;

    private static double Fraction(
        IConfiguration config,
        string key,
        double fallback
    ) =>
        double.TryParse(
            config[key],
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var n
        )
            ? n
            : fallback;

    private static string[] EmailRules(IConfiguration config) =>
        Text(config, "OAUTH_ALLOWED_EMAILS", "")
            .Split(
                ',',
                StringSplitOptions.TrimEntries
                    | StringSplitOptions.RemoveEmptyEntries
            )
            .Select(rule => rule.ToLowerInvariant())
            .ToArray();
}

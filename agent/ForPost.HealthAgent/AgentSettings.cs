using System.Globalization;

namespace ForPost.HealthAgent;

/// <summary>Everything the agent needs, from environment variables.</summary>
public sealed record AgentSettings
{
    public const string DefaultLlmBaseUrl = "https://openrouter.ai/api/v1";
    public const string DefaultLlmModel = "anthropic/claude-sonnet-4.5";

    public required Uri ForPostUrl { get; init; }
    public required string ForPostApiKey { get; init; }
    public Uri LlmBaseUrl { get; init; } = new(DefaultLlmBaseUrl);
    public string LlmApiKey { get; init; } = "";
    public string LlmModel { get; init; } = DefaultLlmModel;
    public string TelegramBotToken { get; init; } = "";
    public string TelegramChatId { get; init; } = "";
    public string ReportLanguage { get; init; } = "Russian";
    public int SinceHours { get; init; } = 168;
    public bool ForceDryRun { get; init; }

    /// <summary>
    /// Without a Telegram destination the report goes to stdout only.
    /// </summary>
    public bool DryRun =>
        ForceDryRun
        || TelegramBotToken.Length == 0
        || TelegramChatId.Length == 0;

    public static AgentSettings FromEnvironment(Func<string, string?> env) =>
        new()
        {
            ForPostUrl = new Uri(Required(env, "FORPOST_URL")),
            ForPostApiKey = Required(env, "FORPOST_API_KEY"),
            LlmBaseUrl = new Uri(
                Optional(env, "LLM_BASE_URL", DefaultLlmBaseUrl)
            ),
            LlmApiKey = Optional(env, "LLM_API_KEY", ""),
            LlmModel = Optional(env, "LLM_MODEL", DefaultLlmModel),
            TelegramBotToken = Optional(env, "TELEGRAM_BOT_TOKEN", ""),
            TelegramChatId = Optional(env, "TELEGRAM_CHAT_ID", ""),
            ReportLanguage = Optional(env, "REPORT_LANGUAGE", "Russian"),
            SinceHours = Hours(env("SINCE_HOURS")),
            ForceDryRun = IsOn(Optional(env, "DRY_RUN", "")),
        };

    private static int Hours(string? text) =>
        int.TryParse(
            text,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var hours
        )
            ? hours
            : 168;

    private static bool IsOn(string text) =>
        text.ToLowerInvariant() is "1" or "true" or "yes";

    private static string Required(Func<string, string?> env, string key) =>
        env(key) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"{key} is not set");

    private static string Optional(
        Func<string, string?> env,
        string key,
        string fallback
    ) => env(key) is { Length: > 0 } value ? value : fallback;
}

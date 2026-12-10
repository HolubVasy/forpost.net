using Microsoft.Extensions.AI;

namespace ForPost.HealthAgent;

/// <summary>
/// One run = one report. Scheduling (weekly) is the host's job: cron or a timer
/// starts the container, the agent reads, writes three lines, sends them,
/// exits. --tools-only connects and prints which tools the gate granted, no
/// model call.
/// </summary>
public static class AgentEntryPoint
{
    private static readonly TimeSpan RunLimit = TimeSpan.FromMinutes(5);

    public static async Task<int> Main(string[] args)
    {
        var settings = AgentSettings.FromEnvironment(
            Environment.GetEnvironmentVariable
        );
        using var timeout = new CancellationTokenSource(RunLimit);
        await using var forpost = await ForPostConnection.OpenAsync(
            settings,
            timeout.Token
        );
        ReportGrantedTools(forpost.Tools);
        if (forpost.Tools.Count == 0)
            return Refuse();
        if (args.Contains("--tools-only"))
            return 0;
        await ReportAsync(settings, forpost.Tools, timeout.Token);
        return 0;
    }

    private static int Refuse()
    {
        Console.Error.WriteLine("No read-only tools granted; refusing to run.");
        return 2;
    }

    /// <summary>
    /// One run: the model writes the report, the sink sends it.
    /// </summary>
    private static async Task ReportAsync(
        AgentSettings settings,
        IEnumerable<AITool> tools,
        CancellationToken cancellationToken
    )
    {
        var report = await new HealthReporter(settings).WriteReportAsync(
            [.. tools],
            cancellationToken
        );
        await CreateSink(settings).SendAsync(
            $"Server weekly health\n{report}",
            cancellationToken
        );
    }

    private static void ReportGrantedTools(IEnumerable<AITool> tools)
    {
        var names = string.Join(", ", tools.Select(tool => tool.Name));
        Console.Error.WriteLine(
            $"Tools granted: {(names.Length > 0 ? names : "none")}"
        );
    }

    private static IReportSink CreateSink(AgentSettings settings) =>
        settings.DryRun
            ? new ConsoleSink()
            : new TelegramSink(
                new HttpClient(),
                settings.TelegramBotToken,
                settings.TelegramChatId
            );
}

using System.ClientModel;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI;
using OpenAI.Chat;

namespace ForPost.HealthAgent;

/// <summary>
/// The agent itself, on Microsoft Agent Framework. It decides which tools to
/// call and turns their raw JSON into three plain lines for a human. The model
/// sits behind any OpenAI-compatible endpoint (OpenRouter by default), so the
/// vendor is a setting, not a dependency.
/// </summary>
public sealed class HealthReporter(AgentSettings settings)
{
    public async Task<string> WriteReportAsync(
        IList<AITool> tools,
        CancellationToken cancellationToken
    )
    {
        if (settings.LlmApiKey.Length == 0)
            throw new InvalidOperationException("LLM_API_KEY is not set");
        var response = await CreateAgent(tools).RunAsync(
            "Review the server now and write the weekly report.",
            cancellationToken: cancellationToken
        );
        return response.Text.Trim();
    }

    private AIAgent CreateAgent(IList<AITool> tools) =>
        CreateChatClient()
            .AsAIAgent(
                instructions: Instructions(settings),
                name: "forpost-health",
                description: "Weekly read-only health review of one server",
                tools: tools
            );

    internal static string Instructions(AgentSettings settings) =>
        $"""
            You review the health of one Linux server once a week for its
            owner, a developer.
            First call container_status with
            since_hours={settings.SinceHours}, then call diagnostics.
            Then write the report in {settings.ReportLanguage}: exactly three
            short lines, plain text, no markdown, no greeting, no sign-off.
            Line 1: what is fine, in one sentence with the key numbers.
            Line 2: what is wrong or degrading: containers that are down,
            unhealthy, restarting, exited with an error or logging errors,
            low memory, failed checks. Name the containers.
            If nothing is wrong, say so.
            Line 3: one concrete recommendation (what to clean, restart or
            look at), or that nothing needs doing.
            State only facts present in the tool results. You can only read;
            never claim you changed anything.
            """;

    private IChatClient CreateChatClient() =>
        new ChatClient(
            settings.LlmModel,
            new ApiKeyCredential(settings.LlmApiKey),
            new OpenAIClientOptions { Endpoint = settings.LlmBaseUrl }
        ).AsIChatClient();
}

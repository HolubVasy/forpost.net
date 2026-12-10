using ModelContextProtocol.Client;

namespace ForPost.HealthAgent;

/// <summary>
/// Opens an MCP session to ForPost and hands back only the gated, read-only
/// tools.
/// </summary>
public sealed class ForPostConnection : IAsyncDisposable
{
    private readonly McpClient _client;

    private ForPostConnection(
        McpClient client,
        IReadOnlyList<McpClientTool> tools
    )
    {
        _client = client;
        Tools = tools;
    }

    public IReadOnlyList<McpClientTool> Tools { get; }

    public static async Task<ForPostConnection> OpenAsync(
        AgentSettings settings,
        CancellationToken cancellationToken
    )
    {
        var client = await McpClient.CreateAsync(
            Transport(settings),
            cancellationToken: cancellationToken
        );
        var offered = await client.ListToolsAsync(
            cancellationToken: cancellationToken
        );
        return new ForPostConnection(
            client,
            ToolGate.Select(offered, tool => tool.ProtocolTool)
        );
    }

    /// <summary>Streamable HTTP to ForPost, authenticated by API key.</summary>
    private static HttpClientTransport Transport(AgentSettings settings) =>
        new(
            new HttpClientTransportOptions
            {
                Name = "forpost",
                Endpoint = settings.ForPostUrl,
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = new Dictionary<string, string>
                {
                    ["X-API-Key"] = settings.ForPostApiKey,
                },
            }
        );

    public ValueTask DisposeAsync() => _client.DisposeAsync();
}

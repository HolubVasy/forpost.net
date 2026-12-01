using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ForPost.Tests;

/// <summary>Both transports end to end, through the real host.</summary>
public sealed class ApiTests : IDisposable
{
    private const string Key = "test-key";

    private readonly TempDirs _dirs = new();
    private readonly WebApplicationFactory<Program> _factory;

    public ApiTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
            .UseSetting("API_KEY", Key)
            .UseSetting("WORKSPACE_ROOT", _dirs.Workspace)
            .UseSetting("LOGS_DIR", _dirs.Logs)
            .UseSetting("WHITELIST_PATH", Path.Combine(_dirs.Root, "whitelist.config")));
    }

    public void Dispose()
    {
        _factory.Dispose();
        _dirs.Dispose();
    }

    private HttpClient Client(string? key = Key)
    {
        var client = _factory.CreateClient();
        if (key is not null)
            client.DefaultRequestHeaders.Add("X-API-Key", key);
        return client;
    }

    [Fact]
    public async Task Health_is_open_and_everything_else_needs_the_key()
    {
        Assert.Equal(HttpStatusCode.OK, (await Client(null).GetAsync("/health")).StatusCode);
        var missing = await Client(null).PostAsJsonAsync("/execute", new { command = "ls", mode = "read-only" });
        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        Assert.Contains("Missing API key", await missing.Content.ReadAsStringAsync());
        var wrong = await Client("nope").GetAsync("/diagnostics");
        Assert.Contains("Invalid API key", await wrong.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Rest_execute_speaks_snake_case_and_reports_denials_as_detail()
    {
        var ok = await Client().PostAsJsonAsync("/execute", new { command = "echo hi", mode = "read-only" });
        var body = await ok.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("hi\n", body.GetProperty("stdout").GetString());
        Assert.Equal(0, body.GetProperty("exit_code").GetInt32());

        var denied = await Client().PostAsJsonAsync("/execute", new { command = "rm -rf /", mode = "read-only" });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Contains("\"detail\"", await denied.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Mcp_rejects_requests_without_credentials()
    {
        var response = await Client(null).SendAsync(McpRequest("tools/list", new { }));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Mcp_lists_all_ten_tools_with_the_mode_enum()
    {
        var result = await McpAsync("tools/list", new { });
        var names = result.GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToHashSet();
        Assert.Equal(
            ["execute_command", "write_file_tool", "read_file_tool", "delete_file_tool", "run_async",
             "job_status", "job_kill", "diagnostics", "container_status", "reset"],
            names);
        var execute = result.GetProperty("tools").EnumerateArray().First(t => t.GetProperty("name").GetString() == "execute_command");
        var modes = execute.GetProperty("inputSchema").GetProperty("properties").GetProperty("mode").GetProperty("enum");
        Assert.Equal(["read-only", "whitelist", "full-access"], modes.EnumerateArray().Select(m => m.GetString()));
    }

    [Fact]
    public async Task Mcp_tool_errors_carry_the_domain_reason()
    {
        var result = await McpAsync("tools/call", new
        {
            name = "write_file_tool",
            arguments = new { path = "x.txt", content = "x", mode = "read-only" },
        });
        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.Contains("requires full-access", result.GetProperty("content")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task Mcp_keeps_null_fields_like_the_original()
    {
        var result = await McpAsync("tools/call", new { name = "diagnostics", arguments = new { } });
        var report = JsonDocument.Parse(result.GetProperty("content")[0].GetProperty("text").GetString()!).RootElement;
        Assert.True(report.GetProperty("recent").TryGetProperty("last_app_issue", out _));
        Assert.True(report.GetProperty("recent").GetProperty("commands").TryGetProperty("last_failure", out _));
    }

    [Fact]
    public async Task Mcp_serves_the_manual_resource()
    {
        var result = await McpAsync("resources/read", new { uri = "forpost://manual" });
        Assert.StartsWith("# ForPost", result.GetProperty("contents")[0].GetProperty("text").GetString());
    }

    private async Task<JsonElement> McpAsync(string method, object parameters)
    {
        var response = await Client().SendAsync(McpRequest(method, parameters));
        response.EnsureSuccessStatusCode();
        var text = await response.Content.ReadAsStringAsync();
        var json = text.Split('\n').FirstOrDefault(line => line.StartsWith("data:"))?[5..] ?? text;
        return JsonDocument.Parse(json).RootElement.GetProperty("result");
    }

    private static HttpRequestMessage McpRequest(string method, object parameters)
    {
        var body = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method, @params = parameters });
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Accept", "application/json, text/event-stream");
        return request;
    }
}

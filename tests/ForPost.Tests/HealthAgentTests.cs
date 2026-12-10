using ForPost.HealthAgent;
using ModelContextProtocol.Protocol;

namespace ForPost.Tests;

public sealed class HealthAgentTests
{
    private static Tool Described(string name, bool? readOnly) =>
        new()
        {
            Name = name,
            Annotations = readOnly is null
                ? null
                : new ToolAnnotations { ReadOnlyHint = readOnly },
        };

    [Fact]
    public void Gate_grants_only_allow_listed_tools_the_server_marks_read_only()
    {
        Tool[] offered =
        [
            Described("container_status", true),
            Described("diagnostics", true),
            Described("execute_command", false),
            Described("reset", false),
            Described("read_file_tool", true),
        ];
        var granted = ToolGate
            .Select(offered, tool => tool)
            .Select(tool => tool.Name);
        Assert.Equal(["container_status", "diagnostics"], granted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public void Gate_refuses_allow_listed_tool_not_declared_read_only(
        bool? readOnly
    ) => Assert.False(ToolGate.IsGranted(Described("diagnostics", readOnly)));

    [Fact]
    public void Settings_fall_back_to_a_dry_run_without_telegram()
    {
        var env = new Dictionary<string, string>
        {
            ["FORPOST_URL"] = "http://forpost-net:8000/mcp",
            ["FORPOST_API_KEY"] = "k",
        };
        var settings = AgentSettings.FromEnvironment(key =>
            env.GetValueOrDefault(key)
        );
        Assert.True(settings.DryRun);
        Assert.Equal(168, settings.SinceHours);
        Assert.Equal(AgentSettings.DefaultLlmModel, settings.LlmModel);
    }

    [Fact]
    public void Settings_require_the_forpost_endpoint() =>
        Assert.Throws<InvalidOperationException>(() =>
            AgentSettings.FromEnvironment(_ => null)
        );

    [Fact]
    public void Instructions_pin_the_window_and_the_language()
    {
        var settings = new AgentSettings
        {
            ForPostUrl = new Uri("http://x"),
            ForPostApiKey = "k",
            SinceHours = 24,
            ReportLanguage = "English",
        };
        var text = HealthReporter.Instructions(settings);
        Assert.Contains("since_hours=24", text);
        Assert.Contains("in English", text);
    }
}

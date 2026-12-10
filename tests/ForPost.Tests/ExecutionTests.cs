using System.Diagnostics;
using System.Text;
using ForPost.Commands;

namespace ForPost.Tests;

public sealed class TailBufferTests
{
    [Fact]
    public void Keeps_only_the_tail_and_reports_what_was_dropped()
    {
        var buffer = new TailBuffer(5);
        buffer.Append(Encoding.UTF8.GetBytes("hello "));
        buffer.Append(Encoding.UTF8.GetBytes("world"));
        Assert.Equal(
            "[... 6 earlier bytes truncated ...]\nworld",
            buffer.ToText()
        );
    }

    [Fact]
    public void Zero_capacity_means_unbounded()
    {
        var buffer = new TailBuffer(0);
        buffer.Append(Encoding.UTF8.GetBytes(new string('x', 10_000)));
        Assert.Equal(10_000, buffer.ToText().Length);
    }
}

public sealed class ChildEnvironmentTests
{
    private static readonly Dictionary<string, string> Host = new()
    {
        ["API_KEY"] = "secret",
        ["GITHUB_TOKEN"] = "personal",
        ["GITHUB_WORK_TOKEN"] = "work",
    };

    private static Dictionary<string, string?> Apply(TokenScope scope)
    {
        var env = new Dictionary<string, string?>
        {
            ["API_KEY"] = "secret",
            ["GH_TOKEN"] = "x",
            ["GITHUB_TOKEN"] = "personal",
            ["GITHUB_WORK_TOKEN"] = "work",
            ["PATH"] = "/bin",
        };
        ChildEnvironment.Apply(env, scope, key => Host.GetValueOrDefault(key));
        return env;
    }

    [Fact]
    public void Read_only_scope_sees_no_secret_at_all()
    {
        var env = Apply(TokenScope.None);
        Assert.Equal(["PATH"], env.Keys);
    }

    [Fact]
    public void Personal_scope_exposes_the_personal_token_under_both_names()
    {
        var env = Apply(TokenScope.Personal);
        Assert.Equal("personal", env["GITHUB_TOKEN"]);
        Assert.Equal("personal", env["GH_TOKEN"]);
        Assert.False(env.ContainsKey("API_KEY"));
        Assert.False(env.ContainsKey("GITHUB_WORK_TOKEN"));
    }

    [Fact]
    public void Work_scope_exposes_only_the_work_token()
    {
        var env = Apply(TokenScope.Work);
        Assert.Equal("work", env["GITHUB_TOKEN"]);
        Assert.Equal("work", env["GH_TOKEN"]);
    }
}

public sealed class CommandRunnerTests : IDisposable
{
    private readonly TempDirs _dirs = new();

    public void Dispose() => _dirs.Dispose();

    private CommandRunner Runner(int cap = 100_000) =>
        new(
            _dirs.Settings(s => s with { MaxOutputChars = cap }),
            new ProcessRunner()
        );

    [Fact]
    public async Task Captures_stdout_stderr_and_exit_code()
    {
        var output = await Runner()
            .RunAsync(
                "echo out; echo err >&2; exit 3",
                TimeSpan.FromSeconds(10),
                Privilege.For(Mode.FullAccess)
            );
        Assert.Equal("out\n", output.Stdout);
        Assert.Equal("err\n", output.Stderr);
        Assert.Equal(3, output.ExitCode);
        Assert.False(output.TimedOut);
    }

    [Fact]
    public async Task Timeout_kills_the_whole_tree_and_returns_minus_one()
    {
        var clock = Stopwatch.StartNew();
        var output = await Runner()
            .RunAsync(
                "sleep 30 | cat",
                TimeSpan.FromSeconds(1),
                Privilege.For(Mode.FullAccess)
            );
        Assert.True(output.TimedOut);
        Assert.Equal(-1, output.ExitCode);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Output_is_capped_to_the_tail()
    {
        var output = await Runner(cap: 100)
            .RunAsync(
                "seq 1 10000",
                TimeSpan.FromSeconds(10),
                Privilege.For(Mode.FullAccess)
            );
        Assert.StartsWith("[... ", output.Stdout);
        Assert.EndsWith("10000\n", output.Stdout);
    }

    [Fact]
    public async Task Stripped_secrets_never_reach_the_child()
    {
        Environment.SetEnvironmentVariable("GITHUB_WORK_TOKEN", "work-secret");
        try
        {
            var output = await Runner()
                .RunAsync(
                    "echo ${GITHUB_WORK_TOKEN:-none}",
                    TimeSpan.FromSeconds(10),
                    Privilege.For(Mode.FullAccess)
                );
            Assert.Equal("none\n", output.Stdout);
        }
        finally
        {
            Environment.SetEnvironmentVariable("GITHUB_WORK_TOKEN", null);
        }
    }

    [Fact]
    public void Without_a_restricted_user_commands_run_in_process()
    {
        var argv = Runner().Argv("ls", Privilege.For(Mode.ReadOnly));
        Assert.Equal(["/bin/sh", "-c", "ls"], argv);
    }

    [Fact]
    public void With_a_restricted_user_and_sudo_commands_drop_privileges()
    {
        if (!ExecutableLookup.Exists("sudo"))
            return;
        var runner = RestrictedRunner();
        Assert.Equal(
            ["sudo", "-n", "-H", "-u", "forpost-ro", "bash", "-c", "ls"],
            runner.Argv("ls", Privilege.For(Mode.ReadOnly))
        );
        Assert.Equal(
            ["/bin/sh", "-c", "ls"],
            runner.Argv("ls", Privilege.For(Mode.FullAccess))
        );
    }

    private CommandRunner RestrictedRunner()
    {
        var settings = _dirs.Settings(s =>
            s with { RestrictedCommandUser = "forpost-ro" }
        );
        return new(settings, new ProcessRunner());
    }
}

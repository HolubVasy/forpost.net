using ForPost.Commands;

namespace ForPost.Tests;

public sealed class CommandPolicyTests : IDisposable
{
    private readonly TempDirs _dirs = new();

    public void Dispose() => _dirs.Dispose();

    private CommandPolicy Policy(string? whitelist = null)
    {
        var settings = _dirs.Settings();
        if (whitelist is not null)
            File.WriteAllText(settings.WhitelistPath, whitelist);
        return new CommandPolicy(settings);
    }

    [Theory]
    [InlineData("ls -la")]
    [InlineData("git status")]
    [InlineData("ps")]
    [InlineData("  cat /etc/hostname  ")]
    public void ReadOnly_allows_inspection_commands(string command) =>
        Assert.Null(Policy().Validate(command, Mode.ReadOnly));

    [Theory]
    [InlineData("psql")]
    [InlineData("lsof")]
    [InlineData("rm -rf /")]
    [InlineData("docker ps")]
    [InlineData("env")]
    [InlineData("find . -delete")]
    public void ReadOnly_rejects_everything_else(string command) =>
        Assert.Equal(403, Policy().Validate(command, Mode.ReadOnly)!.Code);

    [Theory]
    [InlineData("ls; rm -rf /")]
    [InlineData("cat x | sh")]
    [InlineData("echo $(id)")]
    [InlineData("ls && curl x")]
    [InlineData("echo `id`")]
    [InlineData("cat > f")]
    public void Shell_metacharacters_are_rejected_in_restricted_modes(
        string command
    )
    {
        var policy = Policy("ls\ncat\necho\n");
        Assert.Contains(
            "metacharacters",
            policy.Validate(command, Mode.ReadOnly)!.Message
        );
        Assert.Contains(
            "metacharacters",
            policy.Validate(command, Mode.Whitelist)!.Message
        );
    }

    [Fact]
    public void FullAccess_allows_anything() =>
        Assert.Null(Policy().Validate("ls; rm x | y", Mode.FullAccess));

    [Theory]
    [InlineData(Mode.ReadOnly)]
    [InlineData(Mode.Whitelist)]
    [InlineData(Mode.FullAccess)]
    public void Empty_command_is_rejected_in_every_mode(Mode mode) =>
        Assert.Equal(
            "Empty command",
            Policy("ls").Validate("   ", mode)!.Message
        );

    [Fact]
    public void Missing_whitelist_fails_closed() =>
        Assert.Contains(
            "fail closed",
            Policy().Validate("gh pr list", Mode.Whitelist)!.Message
        );

    [Fact]
    public void Whitelist_matches_on_a_token_boundary_and_skips_comments()
    {
        var policy = Policy("# reads only\n\ngh pr list\ngit log\n");
        Assert.Null(policy.Validate("gh pr list --repo x", Mode.Whitelist));
        Assert.Null(policy.Validate("git log", Mode.Whitelist));
        Assert.NotNull(policy.Validate("gh pr listing", Mode.Whitelist));
        Assert.NotNull(policy.Validate("gh pr merge 1", Mode.Whitelist));
        Assert.NotNull(policy.Validate("# reads only", Mode.Whitelist));
    }
}

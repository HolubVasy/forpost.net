using ForPost.Application;
using ForPost.Commands;
using ForPost.Files;

namespace ForPost.Tests;

public sealed class ServiceTests : IDisposable
{
    private readonly TempDirs _dirs = new();

    public void Dispose() => _dirs.Dispose();

    [Theory]
    [InlineData(Mode.ReadOnly)]
    [InlineData(Mode.Whitelist)]
    public void Writes_and_deletes_require_full_access(Mode mode)
    {
        var service = Graph.Service(_dirs.Settings());
        Assert.Equal(
            "write_file requires full-access mode",
            service.Write("x.txt", "x", FileEncoding.Text, mode).Error!.Message
        );
        Assert.Equal(
            "delete_file requires full-access mode",
            service.Delete("x.txt", mode).Error!.Message
        );
    }

    [Fact]
    public async Task The_read_only_kill_switch_blocks_every_change()
    {
        var service = ReadOnlyService();
        var run = await service.RunCommandAsync("echo x", Mode.FullAccess, 10);
        Assert.Equal(403, run.Error!.Code);
        var job = service.StartJob("echo x", Mode.FullAccess, 10);
        Assert.Equal(403, job.Error!.Code);
        var write = service.Write(
            "x.txt",
            "x",
            FileEncoding.Text,
            Mode.FullAccess
        );
        Assert.Equal(403, write.Error!.Code);
        Assert.Equal(403, (await service.ResetAsync("logs")).Error!.Code);
    }

    [Fact]
    public async Task The_read_only_kill_switch_still_allows_reading()
    {
        var service = ReadOnlyService();
        Assert.True((await service.ResetAsync("jobs")).IsSuccess);
        var read = await service.RunCommandAsync("echo x", Mode.ReadOnly, 10);
        Assert.True(read.IsSuccess);
    }

    private ForPostService ReadOnlyService() =>
        Graph.Service(_dirs.Settings(s => s with { ReadOnlyMode = true }));

    [Fact]
    public async Task Every_command_is_audited_with_secrets_redacted()
    {
        var service = Graph.Service(_dirs.Settings());
        await service.RunCommandAsync(
            "echo ghp_ABCDEFGHIJKLMNOPQRSTUV",
            Mode.FullAccess,
            10
        );
        var audit = File.ReadAllText(
            Path.Combine(_dirs.Logs, "commands.jsonl")
        );
        Assert.Contains("\"operation\":\"execute_command\"", audit);
        Assert.Contains("\"mode\":\"full-access\"", audit);
        Assert.Contains("***REDACTED***", audit);
        Assert.DoesNotContain("ghp_ABCDEFGHIJKLMNOPQRSTUV", audit);
    }

    [Fact]
    public async Task Reset_rejects_unknown_scopes_and_clears_the_workspace()
    {
        var service = Graph.Service(_dirs.Settings());
        Assert.Equal(400, (await service.ResetAsync("everything")).Error!.Code);
        service.Write("scratch/a.txt", "x", FileEncoding.Text, Mode.FullAccess);
        var reset = (await service.ResetAsync("workspace")).Value!;
        Assert.Equal(1, reset.WorkspaceCleared);
        Assert.Null(reset.JobsCleared);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_dirs.Workspace));
    }

    [Fact]
    public async Task Timeouts_are_clamped_to_the_server_maximum()
    {
        var service = Graph.Service(
            _dirs.Settings(s => s with { MaxTimeoutSeconds = 1 })
        );
        var result = (
            await service.RunCommandAsync("sleep 5", Mode.FullAccess, 9999)
        ).Value!;
        Assert.True(result.TimedOut);
    }

    [Fact]
    public async Task Diagnostics_reports_writable_dirs_and_versions()
    {
        var report = await Graph.Service(_dirs.Settings()).DiagnosticsAsync();
        Assert.True(report.Checks["workspace"].Ok);
        Assert.True(report.Checks["logs"].Ok);
        Assert.StartsWith(".NET", report.Versions["dotnet"]);
        Assert.Equal(0, report.Jobs.Zombies);
    }
}

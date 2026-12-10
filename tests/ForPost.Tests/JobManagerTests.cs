using ForPost.Commands;
using ForPost.Jobs;

namespace ForPost.Tests;

public sealed class JobManagerTests : IDisposable
{
    private static readonly Privilege Full = Privilege.For(Mode.FullAccess);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    private readonly TempDirs _dirs = new();

    public void Dispose() => _dirs.Dispose();

    private JobManager Jobs(int maxConcurrent = 5) =>
        new(
            _dirs.Settings(s => s with { MaxConcurrentJobs = maxConcurrent }),
            new CommandRunner(_dirs.Settings(), new ProcessRunner())
        );

    [Fact]
    public async Task A_job_runs_to_done_and_its_output_is_readable()
    {
        var jobs = Jobs();
        var id = jobs.Start(
            "echo one; echo two >&2",
            TimeSpan.FromSeconds(30),
            Full
        ).Value!;
        var status = await Wait.UntilFinishedAsync(jobs, id, Patience);
        Assert.Equal("done", status.Status);
        Assert.Equal(0, status.ExitCode);
        Assert.Contains("one", status.Output);
        Assert.Contains("two", status.Output);
    }

    [Fact]
    public async Task Offset_paginates_the_output()
    {
        var jobs = Jobs();
        var id = jobs.Start(
            "printf abcdef",
            TimeSpan.FromSeconds(30),
            Full
        ).Value!;
        await Wait.UntilFinishedAsync(jobs, id, Patience);
        var tail = jobs.Status(id, 4).Value!;
        Assert.Equal(
            ("ef", 6L, 6L),
            (tail.Output, tail.NextOffset, tail.TotalBytes)
        );
    }

    [Fact]
    public async Task A_job_past_its_deadline_is_killed_as_timeout()
    {
        var jobs = Jobs();
        var id = jobs.Start("sleep 60", TimeSpan.FromSeconds(1), Full).Value!;
        var status = await Wait.UntilFinishedAsync(jobs, id, Patience);
        Assert.Equal("timeout", status.Status);
        Assert.Equal(-1, status.ExitCode);
    }

    [Fact]
    public async Task Kill_stops_a_running_job()
    {
        var jobs = Jobs();
        var id = jobs.Start("sleep 60", TimeSpan.FromSeconds(120), Full).Value!;
        var killed = await jobs.KillAsync(id);
        Assert.Equal("killed", killed.Value!.Status);
        Assert.False(jobs.Status(id, 0).Value!.Running);
    }

    [Fact]
    public async Task Concurrency_is_capped()
    {
        var jobs = Jobs(maxConcurrent: 1);
        var first = jobs.Start(
            "sleep 60",
            TimeSpan.FromSeconds(120),
            Full
        ).Value!;
        var second = jobs.Start("sleep 60", TimeSpan.FromSeconds(120), Full);
        Assert.Equal(503, second.Error!.Code);
        await jobs.KillAsync(first);
    }

    [Fact]
    public async Task Unknown_job_ids_are_404()
    {
        var jobs = Jobs();
        Assert.Equal(404, jobs.Status("nope", 0).Error!.Code);
        Assert.Equal(404, (await jobs.KillAsync("nope")).Error!.Code);
    }

    [Fact]
    public async Task Purge_kills_everything_and_deletes_logs()
    {
        var jobs = Jobs();
        jobs.Start("sleep 60", TimeSpan.FromSeconds(120), Full);
        Assert.Equal(1, await jobs.PurgeAsync());
        Assert.Equal(0, jobs.Snapshot().Total);
        Assert.Empty(
            Directory.EnumerateFiles(_dirs.Settings().JobsDir, "*.log")
        );
    }
}

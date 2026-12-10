using System.Diagnostics;
using System.Text;
using ForPost.Commands;
using ForPost.Common;
using ForPost.Configuration;

namespace ForPost.Jobs;

/// <summary>
/// Background jobs, minimal by design: hand the command to the shell, do not
/// let it hang, be able to kill it, and do not let jobs pile up. Concurrency is
/// capped, finished jobs and their logs are reaped after a retention window,
/// per-job disk is capped, Shutdown kills everything still running.
/// </summary>
public sealed class JobManager(ForPostSettings settings, CommandRunner commands)
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private readonly Dictionary<string, Job> _jobs = new();
    private readonly Dictionary<string, Process> _processes = new();
    private readonly Lock _lock = new();

    public Result<string> Start(
        string command,
        TimeSpan timeout,
        Privilege privilege
    )
    {
        if (CheckCapacity() is { } full)
            return full;

        var job = NewJob(command);
        var log = new JobLog(job.LogPath);
        var process = Launch(command, privilege);
        lock (_lock)
        {
            _jobs[job.Id] = job;
            _processes[job.Id] = process;
        }
        _ = Task.Run(() => SuperviseAsync(job, process, log, timeout));
        return job.Id;
    }

    public Result<JobStatusView> Status(string jobId, long offset)
    {
        if (Find(jobId) is not { } job)
            return NoSuchJob(jobId);

        var start = Math.Max(0, offset);
        var (chunk, total) = JobLog.ReadSlice(
            job.LogPath,
            start,
            settings.MaxOutputChars
        );
        return StatusView(job, start, chunk, total);
    }

    private static JobStatusView StatusView(
        Job job,
        long start,
        byte[] chunk,
        long total
    ) =>
        new(
            job.Id,
            job.Status.ToWire(),
            job.Status == JobState.Running,
            job.ExitCode,
            Encoding.UTF8.GetString(chunk),
            start,
            start + chunk.Length,
            total,
            job.Truncated
        );

    public async Task<Result<JobKillView>> KillAsync(string jobId)
    {
        Process? process;
        Job? job;
        lock (_lock)
        {
            _jobs.TryGetValue(jobId, out job);
            _processes.TryGetValue(jobId, out process);
        }
        if (job is null)
            return NoSuchJob(jobId);

        if (process is not null && !process.HasExited)
        {
            await ProcessKiller.KillTreeAsync(process);
            job.Finish(JobState.Killed, -1);
        }
        return new JobKillView(jobId, job.Status.ToWire());
    }

    public JobsSnapshot Snapshot()
    {
        lock (_lock)
        {
            var byStatus = _jobs
                .Values.GroupBy(job => job.Status.ToWire())
                .ToDictionary(group => group.Key, group => group.Count());
            var zombies = _jobs.Count(pair => IsZombie(pair.Value));
            return new JobsSnapshot(
                _jobs.Count,
                byStatus.GetValueOrDefault("running"),
                byStatus,
                zombies
            );
        }
    }

    /// <summary>Kills every still-running job (application shutdown).</summary>
    public void Shutdown()
    {
        List<Process> processes;
        lock (_lock)
        {
            processes = _processes.Values.ToList();
            foreach (
                var job in _jobs.Values.Where(job =>
                    job.Status == JobState.Running
                )
            )
                job.MarkKilled();
        }
        foreach (var process in processes.Where(IsAlive))
            ProcessKiller.Kill(process);
    }

    /// <summary>
    /// Kills all jobs and wipes state plus every log file, orphans included.
    /// </summary>
    public async Task<int> PurgeAsync()
    {
        List<Process> processes;
        int count;
        lock (_lock)
        {
            count = _jobs.Count;
            processes = _processes.Values.ToList();
            _jobs.Clear();
            _processes.Clear();
        }
        foreach (var process in processes.Where(IsAlive))
            await ProcessKiller.KillTreeAsync(process);
        DeleteLogFiles();
        return count;
    }

    private Error? CheckCapacity()
    {
        lock (_lock)
        {
            Reap(DateTimeOffset.UtcNow);
            var running = _jobs.Values.Count(job =>
                job.Status == JobState.Running
            );
            return running >= settings.MaxConcurrentJobs
                ? new Error(
                    503,
                    "too many concurrent jobs "
                        + $"(max {settings.MaxConcurrentJobs})"
                )
                : null;
        }
    }

    private Job NewJob(string command)
    {
        Directory.CreateDirectory(settings.JobsDir);
        var id = Guid.NewGuid().ToString("N")[..16];
        return new Job
        {
            Id = id,
            Command = command,
            LogPath = Path.Combine(settings.JobsDir, $"{id}.log"),
        };
    }

    private Process Launch(string command, Privilege privilege)
    {
        var startInfo = commands.BuildStartInfo(command, privilege);
        ProcessRunner.PrepareRedirects(startInfo);
        var process =
            Process.Start(startInfo)
            ?? throw new InvalidOperationException("Could not start job");
        process.StandardInput.Close();
        return process;
    }

    private async Task SuperviseAsync(
        Job job,
        Process process,
        JobLog log,
        TimeSpan timeout
    )
    {
        var pumps = StartPumps(process, log);
        try
        {
            var deadline = DateTimeOffset.UtcNow + timeout;
            await WatchOrFailAsync(job, process, log, deadline);
        }
        finally
        {
            await ProcessRunner.DrainAsync(pumps);
            log.Dispose();
        }
    }

    /// <summary>Any crash of the watcher marks the job as an error.</summary>
    private async Task WatchOrFailAsync(
        Job job,
        Process process,
        JobLog log,
        DateTimeOffset deadline
    )
    {
        try
        {
            await WatchAsync(job, process, log, deadline);
        }
        catch (Exception)
        {
            job.Finish(JobState.Error, null);
        }
    }

    private static Task StartPumps(Process process, JobLog log) =>
        Task.WhenAll(
            Pump(process.StandardOutput, log),
            Pump(process.StandardError, log)
        );

    private static Task Pump(StreamReader reader, JobLog log) =>
        ProcessRunner.PumpAsync(reader.BaseStream, log.Write);

    private async Task WatchAsync(
        Job job,
        Process process,
        JobLog log,
        DateTimeOffset deadline
    )
    {
        while (!await ExitedWithinAsync(process, PollInterval))
        {
            if (LimitBreached(log, deadline) is not { } state)
                continue;
            if (state == JobState.Killed)
                job.Truncated = true;
            await StopAsync(job, process, state);
            return;
        }
        if (job.Status == JobState.Running)
            job.Finish(JobState.Done, process.ExitCode);
    }

    /// <summary>
    /// Timeout first, then the log size cap; null while in bounds.
    /// </summary>
    private JobState? LimitBreached(JobLog log, DateTimeOffset deadline)
    {
        if (DateTimeOffset.UtcNow > deadline)
            return JobState.Timeout;
        if (log.BytesWritten > settings.MaxJobLogBytes)
            return JobState.Killed;
        return null;
    }

    private static async Task StopAsync(
        Job job,
        Process process,
        JobState state
    )
    {
        await ProcessKiller.KillTreeAsync(process);
        job.Finish(state, -1);
    }

    private static async Task<bool> ExitedWithinAsync(
        Process process,
        TimeSpan wait
    )
    {
        using var cts = new CancellationTokenSource(wait);
        try
        {
            await process.WaitForExitAsync(cts.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// Drops finished jobs and their logs older than the retention window.
    /// Caller holds the lock.
    /// </summary>
    private void Reap(DateTimeOffset now)
    {
        var retention = TimeSpan.FromSeconds(settings.JobRetentionSeconds);
        var stale = _jobs
            .Values.Where(job =>
                job.FinishedAt is { } finished && now - finished > retention
            )
            .ToList();
        foreach (var job in stale)
        {
            _jobs.Remove(job.Id);
            _processes.Remove(job.Id);
            TryDelete(job.LogPath);
        }
    }

    private bool IsZombie(Job job) =>
        job.Status == JobState.Running
        && _processes.TryGetValue(job.Id, out var process)
        && process.HasExited;

    private Job? Find(string jobId)
    {
        lock (_lock)
            return _jobs.GetValueOrDefault(jobId);
    }

    private void DeleteLogFiles()
    {
        if (!Directory.Exists(settings.JobsDir))
            return;
        foreach (
            var file in Directory.EnumerateFiles(settings.JobsDir, "*.log")
        )
            TryDelete(file);
    }

    private static bool IsAlive(Process process)
    {
        try
        {
            return !process.HasExited;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static Error NoSuchJob(string jobId) =>
        new(404, $"No such job: {jobId}");
}

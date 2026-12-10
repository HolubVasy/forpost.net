using System.Diagnostics;

namespace ForPost.Commands;

/// <summary>
/// What a finished process produced. ExitCode is -1 on timeout.
/// </summary>
public sealed record ProcessOutput(
    string Stdout,
    string Stderr,
    int ExitCode,
    bool TimedOut
);

/// <summary>
/// Runs a prepared process with bounded output and an optional timeout. Both
/// pipes are drained fully (so the child never blocks on a full pipe) into tail
/// buffers; on timeout the whole process tree is killed.
/// </summary>
public sealed class ProcessRunner
{
    private const int ReadChunk = 65536;
    private static readonly TimeSpan DrainGrace = TimeSpan.FromSeconds(5);

    public async Task<ProcessOutput> RunAsync(
        ProcessStartInfo startInfo,
        TimeSpan? timeout,
        int outputCap
    )
    {
        using var process = Start(startInfo);
        var stdout = new TailBuffer(outputCap);
        var stderr = new TailBuffer(outputCap);
        var pumps = Task.WhenAll(
            PumpAsync(process.StandardOutput.BaseStream, stdout.Append),
            PumpAsync(process.StandardError.BaseStream, stderr.Append)
        );
        var finished = await FinishOrKillAsync(process, timeout);
        await DrainAsync(pumps);
        var exitCode = finished ? process.ExitCode : -1;
        return new(stdout.ToText(), stderr.ToText(), exitCode, !finished);
    }

    private static Process Start(ProcessStartInfo startInfo)
    {
        PrepareRedirects(startInfo);
        var process =
            Process.Start(startInfo)
            ?? throw new InvalidOperationException(
                $"Could not start {startInfo.FileName}"
            );
        process.StandardInput.Close();
        return process;
    }

    /// <summary>True when the process exited by itself in time.</summary>
    private static async Task<bool> FinishOrKillAsync(
        Process process,
        TimeSpan? timeout
    )
    {
        var finished = await WaitForExitAsync(process, timeout);
        if (!finished)
            await ProcessKiller.KillTreeAsync(process);
        return finished;
    }

    internal static void PrepareRedirects(ProcessStartInfo startInfo)
    {
        startInfo.UseShellExecute = false;
        startInfo.RedirectStandardInput = true;
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
    }

    internal delegate void ChunkSink(ReadOnlySpan<byte> chunk);

    internal static async Task PumpAsync(Stream stream, ChunkSink sink)
    {
        var buffer = new byte[ReadChunk];
        try
        {
            int read;
            while ((read = await stream.ReadAsync(buffer)) > 0)
                sink(buffer.AsSpan(0, read));
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // stream closed under us (the process was killed)
        }
    }

    /// <summary>
    /// A grandchild that escaped the kill may hold a pipe open; never wait on
    /// it forever.
    /// </summary>
    internal static async Task DrainAsync(Task pumps)
    {
        try
        {
            await pumps.WaitAsync(DrainGrace);
        }
        catch (TimeoutException) { }
    }

    private static async Task<bool> WaitForExitAsync(
        Process process,
        TimeSpan? timeout
    )
    {
        if (timeout is null)
        {
            await process.WaitForExitAsync();
            return true;
        }
        return await WaitForExitWithinAsync(process, timeout.Value);
    }

    private static async Task<bool> WaitForExitWithinAsync(
        Process process,
        TimeSpan timeout
    )
    {
        using var cts = new CancellationTokenSource(timeout);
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
}

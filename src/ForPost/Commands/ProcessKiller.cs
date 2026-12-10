using System.Diagnostics;

namespace ForPost.Commands;

/// <summary>
/// Kills a command's whole process tree (shell plus pipeline children).
/// </summary>
public static class ProcessKiller
{
    private static readonly TimeSpan ExitGrace = TimeSpan.FromSeconds(5);

    public static async Task KillTreeAsync(Process process)
    {
        Kill(process);
        using var cts = new CancellationTokenSource(ExitGrace);
        try
        {
            await process.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            // a child owned by another user may survive; the caller does not
            // hang on it
        }
    }

    public static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception)
        {
            TryKillRoot(process);
        }
    }

    private static void TryKillRoot(Process process)
    {
        try
        {
            process.Kill();
        }
        catch (Exception)
        {
            // already exited
        }
    }
}

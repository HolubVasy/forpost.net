using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using ForPost.Configuration;

namespace ForPost.Health;

/// <summary>
/// Best effort at startup, POSIX only, never fatal: lock down directory modes
/// so a volume created before privilege separation still hides the audit log
/// and app env from the restricted user. Mirrors the Dockerfile chmods.
/// </summary>
public static class RuntimeHardening
{
    private const UnixFileMode SharedWorkspace =
        UnixFileMode.SetGroup
        | UnixFileMode.UserRead
        | UnixFileMode.UserWrite
        | UnixFileMode.UserExecute
        | UnixFileMode.GroupRead
        | UnixFileMode.GroupWrite
        | UnixFileMode.GroupExecute;

    private const UnixFileMode TraverseOnly =
        UnixFileMode.UserRead
        | UnixFileMode.UserWrite
        | UnixFileMode.UserExecute
        | UnixFileMode.GroupExecute;

    private const UnixFileMode OwnerOnly =
        UnixFileMode.UserRead
        | UnixFileMode.UserWrite
        | UnixFileMode.UserExecute;

    public static void Apply(ForPostSettings settings)
    {
        if (!OperatingSystem.IsLinux())
            return;
        // Group-writable new files, so the shared workspace works both ways
        // (the app as forpost, git and gh as forpost-ro), backed by setgid.
        SetUmask(Convert.ToUInt32("002", 8));
        TrySetMode(settings.WorkspaceRoot, SharedWorkspace);
        if (
            Path.GetDirectoryName(Path.GetFullPath(settings.WorkspaceRoot)) is
            { } home
        )
            TrySetMode(home, TraverseOnly);
        TrySetMode(settings.LogsDir, OwnerOnly);
    }

    [SupportedOSPlatform("linux")]
    private static void TrySetMode(string path, UnixFileMode mode)
    {
        try
        {
            Directory.CreateDirectory(path);
            File.SetUnixFileMode(path, mode);
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void SetUmask(uint mask)
    {
        try
        {
            umask(mask);
        }
        catch (Exception ex)
            when (ex is DllNotFoundException or EntryPointNotFoundException) { }
    }

    [DllImport("libc", EntryPoint = "umask")]
    private static extern uint umask(uint mask);
}

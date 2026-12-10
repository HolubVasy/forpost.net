using System.Diagnostics;
using ForPost.Configuration;

namespace ForPost.Commands;

/// <summary>
/// Turns a shell command plus a privilege into a process. Restricted commands
/// run as RESTRICTED_COMMAND_USER through "sudo -n -H -u"; without a configured
/// user or sudo (local dev) they run in-process. Secrets are scoped per
/// privilege.
/// </summary>
public sealed class CommandRunner(
    ForPostSettings settings,
    ProcessRunner runner
)
{
    public Task<ProcessOutput> RunAsync(
        string command,
        TimeSpan? timeout,
        Privilege privilege
    ) =>
        runner.RunAsync(
            BuildStartInfo(command, privilege),
            timeout,
            settings.MaxOutputChars
        );

    public ProcessStartInfo BuildStartInfo(string command, Privilege privilege)
    {
        var argv = Argv(command, privilege);
        var startInfo = new ProcessStartInfo(argv[0]);
        foreach (var arg in argv.Skip(1))
            startInfo.ArgumentList.Add(arg);
        ChildEnvironment.Apply(startInfo.Environment, privilege.Token);
        return startInfo;
    }

    internal IReadOnlyList<string> Argv(string command, Privilege privilege) =>
        privilege.Restricted && CanDropPrivileges()
            ?
            [
                "sudo",
                "-n",
                "-H",
                "-u",
                settings.RestrictedCommandUser,
                "bash",
                "-c",
                command,
            ]
            : ["/bin/sh", "-c", command];

    private bool CanDropPrivileges() =>
        settings.RestrictedCommandUser.Length > 0
        && OperatingSystem.IsLinux()
        && ExecutableLookup.Exists("sudo");
}

/// <summary>PATH lookup, the equivalent of shutil.which.</summary>
public static class ExecutableLookup
{
    public static bool Exists(string name) =>
        (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(dir => File.Exists(Path.Combine(dir, name)));
}

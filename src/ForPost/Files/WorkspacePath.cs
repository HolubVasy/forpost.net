using ForPost.Common;

namespace ForPost.Files;

/// <summary>
/// Confines a requested path to the workspace. Compares whole path segments (a
/// sibling such as "workspace-evil" does not pass a plain prefix test) and
/// follows symlinks, so a link pointing out of the workspace is rejected too.
/// </summary>
public static class WorkspacePath
{
    public static Result<string> Resolve(string workspaceRoot, string requested)
    {
        var root = RealPath(Path.GetFullPath(workspaceRoot));
        var resolved = RealPath(
            Path.GetFullPath(Path.Combine(root, requested))
        );
        return IsInside(resolved, root)
            ? resolved
            : new Error(403, "Path escapes workspace boundary");
    }

    internal static bool IsInside(string path, string root) =>
        path == root
        || path.StartsWith(
            root.TrimEnd(Path.DirectorySeparatorChar)
                + Path.DirectorySeparatorChar,
            StringComparison.Ordinal
        );

    /// <summary>
    /// Resolves symlinks component by component; missing tail components stay
    /// as they are.
    /// </summary>
    internal static string RealPath(string fullPath)
    {
        var root = Path.GetPathRoot(fullPath)!;
        var current = root;
        foreach (
            var part in fullPath[root.Length..]
                .Split(
                    Path.DirectorySeparatorChar,
                    StringSplitOptions.RemoveEmptyEntries
                )
        )
            current = FollowLink(Path.Combine(current, part));
        return current;
    }

    private static string FollowLink(string path)
    {
        FileSystemInfo info = Directory.Exists(path)
            ? new DirectoryInfo(path)
            : new FileInfo(path);
        if (info.LinkTarget is null)
            return path;
        return info.ResolveLinkTarget(returnFinalTarget: true)?.FullName
            ?? path;
    }
}

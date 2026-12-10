using ModelContextProtocol.Protocol;

namespace ForPost.HealthAgent;

/// <summary>
/// Decides which server tools the agent may hold. Two independent locks: a tool
/// must be on the agent's own allow list AND the server must declare it
/// read-only. If the server ever renames a write tool into the list, or someone
/// widens the list by mistake, the agent still cannot receive anything that
/// changes state.
/// </summary>
public static class ToolGate
{
    public static readonly IReadOnlySet<string> AllowList = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "container_status",
        "diagnostics",
    };

    public static IReadOnlyList<T> Select<T>(
        IEnumerable<T> tools,
        Func<T, Tool> describe
    ) => tools.Where(tool => IsGranted(describe(tool))).ToList();

    internal static bool IsGranted(Tool tool) =>
        AllowList.Contains(tool.Name) && tool.Annotations?.ReadOnlyHint == true;
}

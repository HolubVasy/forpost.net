using System.ComponentModel;
using ModelContextProtocol.Server;

namespace ForPost.Mcp;

[McpServerResourceType]
public sealed class ForPostResources
{
    [McpServerResource(
        UriTemplate = "forpost://manual",
        Name = "ForPost manual",
        Title = "ForPost manual",
        MimeType = "text/markdown"
    )]
    [Description(
        "Human-readable reference: modes, sync vs async jobs, files, limits."
    )]
    public static string Manual() => ForPostManual.Reference;
}

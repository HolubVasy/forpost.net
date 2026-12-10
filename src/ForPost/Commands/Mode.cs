using System.Text.Json.Serialization;

namespace ForPost.Commands;

/// <summary>
/// Per-call execution mode. Wire names match the Python original.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<Mode>))]
public enum Mode
{
    [JsonStringEnumMemberName("read-only")]
    ReadOnly,

    [JsonStringEnumMemberName("whitelist")]
    Whitelist,

    [JsonStringEnumMemberName("full-access")]
    FullAccess,
}

public static class ModeExtensions
{
    public static string ToWire(this Mode mode) =>
        mode switch
        {
            Mode.ReadOnly => "read-only",
            Mode.Whitelist => "whitelist",
            _ => "full-access",
        };
}

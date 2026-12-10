using System.Text;
using System.Text.Json.Serialization;
using ForPost.Common;
using ForPost.Configuration;

namespace ForPost.Files;

[JsonConverter(typeof(JsonStringEnumConverter<FileEncoding>))]
public enum FileEncoding
{
    [JsonStringEnumMemberName("text")]
    Text,

    [JsonStringEnumMemberName("base64")]
    Base64,
}

public sealed record WriteFileView(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("size")] long Size
);

public sealed record ReadFileView(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("content")] string Content,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("offset")] long Offset,
    [property: JsonPropertyName("next_offset")] long NextOffset,
    [property: JsonPropertyName("truncated")] bool Truncated
);

public sealed record DeleteFileView(
    [property: JsonPropertyName("path")] string Path
);

/// <summary>
/// File operations confined to the workspace. Reads are bounded slices so a
/// huge file cannot blow up memory or the caller's context; mode checks live in
/// the service layer, not here.
/// </summary>
public sealed class WorkspaceFiles(ForPostSettings settings)
{
    public Result<WriteFileView> Write(
        string path,
        string content,
        FileEncoding encoding
    )
    {
        var resolved = WorkspacePath.Resolve(settings.WorkspaceRoot, path);
        if (!resolved.IsSuccess)
            return resolved.Error!;
        if (Decode(content, encoding) is not { } bytes)
            return new Error(400, "Content is not valid base64");

        Directory.CreateDirectory(Path.GetDirectoryName(resolved.Value!)!);
        File.WriteAllBytes(resolved.Value!, bytes);
        return new WriteFileView(resolved.Value!, bytes.Length);
    }

    public Result<ReadFileView> Read(
        string path,
        FileEncoding encoding,
        long offset,
        int? length
    )
    {
        var resolved = WorkspacePath.Resolve(settings.WorkspaceRoot, path);
        if (!resolved.IsSuccess)
            return resolved.Error!;
        if (CheckIsFile(resolved.Value!, path, "read") is { } missing)
            return missing;

        return ReadView(resolved.Value!, encoding, offset, length);
    }

    private ReadFileView ReadView(
        string fullPath,
        FileEncoding encoding,
        long offset,
        int? length
    )
    {
        var start = Math.Max(0, offset);
        var (data, total) = ReadSlice(fullPath, start, Limit(length));
        var next = start + data.Length;
        return new ReadFileView(
            fullPath,
            Encode(data, encoding),
            total,
            start,
            next,
            next < total
        );
    }

    private int Limit(int? length) =>
        Math.Clamp(
            length ?? settings.MaxOutputChars,
            0,
            settings.MaxOutputChars
        );

    public Result<DeleteFileView> Delete(string path)
    {
        var resolved = WorkspacePath.Resolve(settings.WorkspaceRoot, path);
        if (!resolved.IsSuccess)
            return resolved.Error!;
        if (CheckIsFile(resolved.Value!, path, "delete") is { } missing)
            return missing;

        File.Delete(resolved.Value!);
        return new DeleteFileView(resolved.Value!);
    }

    /// <summary>
    /// Removes everything under the workspace (reset scope "workspace").
    /// </summary>
    public int Clear()
    {
        if (!Directory.Exists(settings.WorkspaceRoot))
            return 0;
        var removed = 0;
        foreach (
            var entry in new DirectoryInfo(
                settings.WorkspaceRoot
            ).EnumerateFileSystemInfos()
        )
            removed += TryRemove(entry) ? 1 : 0;
        return removed;
    }

    private static Error? CheckIsFile(
        string resolved,
        string requested,
        string verb
    )
    {
        if (Directory.Exists(resolved))
            return new Error(400, $"Cannot {verb} a directory");
        return File.Exists(resolved)
            ? null
            : new Error(404, $"File not found: {requested}");
    }

    private static (byte[] Data, long Total) ReadSlice(
        string path,
        long offset,
        int limit
    )
    {
        using var file = File.OpenRead(path);
        file.Seek(offset, SeekOrigin.Begin);
        var buffer = new byte[limit];
        var read = file.ReadAtLeast(buffer, limit, throwOnEndOfStream: false);
        return (buffer[..read], file.Length);
    }

    private static byte[]? Decode(string content, FileEncoding encoding)
    {
        if (encoding == FileEncoding.Text)
            return Encoding.UTF8.GetBytes(content);
        try
        {
            return Convert.FromBase64String(content);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static string Encode(byte[] data, FileEncoding encoding) =>
        encoding == FileEncoding.Base64
            ? Convert.ToBase64String(data)
            : Encoding.UTF8.GetString(data);

    private static bool TryRemove(FileSystemInfo entry)
    {
        try
        {
            if (entry is DirectoryInfo directory && entry.LinkTarget is null)
                directory.Delete(recursive: true);
            else
                entry.Delete();
            return true;
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

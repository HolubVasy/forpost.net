namespace ForPost.Jobs;

/// <summary>
/// A job's output file. stdout and stderr are pumped into it chunk by chunk and
/// flushed at once, so output never buffers in memory and pollers see it live.
/// </summary>
internal sealed class JobLog : IDisposable
{
    private readonly FileStream _stream;
    private readonly Lock _lock = new();
    private long _written;

    public JobLog(string path)
    {
        _stream = new FileStream(
            path,
            FileMode.Create,
            FileAccess.Write,
            FileShare.ReadWrite | FileShare.Delete
        );
    }

    public long BytesWritten => Interlocked.Read(ref _written);

    public void Write(ReadOnlySpan<byte> chunk)
    {
        lock (_lock)
        {
            if (!_stream.CanWrite)
                return;
            _stream.Write(chunk);
            _stream.Flush();
            _written += chunk.Length;
        }
    }

    public void Dispose()
    {
        lock (_lock)
            _stream.Dispose();
    }

    /// <summary>
    /// Reads up to limit bytes from offset, tolerating a file that is being
    /// written.
    /// </summary>
    public static (byte[] Chunk, long Total) ReadSlice(
        string path,
        long offset,
        int limit
    )
    {
        if (!File.Exists(path))
            return ([], 0);
        using var file = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete
        );
        file.Seek(Math.Max(0, offset), SeekOrigin.Begin);
        var buffer = new byte[limit];
        var read = file.ReadAtLeast(buffer, limit, throwOnEndOfStream: false);
        return (buffer[..read], file.Length);
    }
}

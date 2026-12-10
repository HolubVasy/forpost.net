using System.Text;

namespace ForPost.Commands;

/// <summary>
/// Keeps only the last N bytes of a stream (the tail, where a command's
/// conclusion or final error usually is) and counts what was dropped, so a
/// command printing gigabytes cannot spike memory. Capacity 0 means unbounded.
/// </summary>
public sealed class TailBuffer(int capacity)
{
    private readonly LinkedList<byte[]> _chunks = new();
    private readonly Lock _lock = new();
    private long _length;
    private long _discarded;

    public void Append(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
            return;
        lock (_lock)
        {
            _chunks.AddLast(data.ToArray());
            _length += data.Length;
            TrimToCapacity();
        }
    }

    public string ToText()
    {
        lock (_lock)
        {
            var body = Encoding.UTF8.GetString(Concat());
            return _discarded > 0
                ? $"[... {_discarded} earlier bytes truncated ...]\n{body}"
                : body;
        }
    }

    private void TrimToCapacity()
    {
        if (capacity <= 0)
            return;
        while (_length > capacity)
        {
            var first = _chunks.First!;
            var excess = _length - capacity;
            var drop = (int)Math.Min(excess, first.Value.Length);
            if (drop == first.Value.Length)
                _chunks.RemoveFirst();
            else
                first.Value = first.Value[drop..];
            _length -= drop;
            _discarded += drop;
        }
    }

    private byte[] Concat()
    {
        var all = new byte[_length];
        var position = 0;
        foreach (var chunk in _chunks)
        {
            chunk.CopyTo(all, position);
            position += chunk.Length;
        }
        return all;
    }
}

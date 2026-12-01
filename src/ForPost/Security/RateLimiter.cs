using ForPost.Configuration;

namespace ForPost.Security;

/// <summary>
/// One sliding one-minute window (single-user system): a runaway-loop guard.
/// The reverse proxy's limit is the real flood gate.
/// </summary>
public sealed class RateLimiter(ForPostSettings settings, TimeProvider clock)
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly Queue<DateTimeOffset> _requests = new();
    private readonly Lock _lock = new();

    public bool TryAcquire()
    {
        var now = clock.GetUtcNow();
        lock (_lock)
        {
            while (_requests.Count > 0 && _requests.Peek() <= now - Window)
                _requests.Dequeue();
            if (_requests.Count >= settings.RateLimitPerMinute)
                return false;
            _requests.Enqueue(now);
            return true;
        }
    }
}

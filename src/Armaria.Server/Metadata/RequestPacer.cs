using System;
using System.Threading;
using System.Threading.Tasks;

namespace Armaria.Server.Metadata;

// Spaces out every request to a metadata source, from every caller (the lookup worker,
// Identify, Refresh, cover downloads), so the server never goes over the source's rate
// limit however many things want it at once.
public sealed class RequestPacer
{
    private readonly object _lock = new object();
    private readonly TimeSpan _interval;
    private readonly TimeProvider _time;
    private DateTimeOffset _nextSlot = DateTimeOffset.MinValue;

    public RequestPacer(TimeSpan interval, TimeProvider time)
    {
        _interval = interval;
        _time = time;
    }

    public TimeSpan Interval => _interval;

    // Open Library's documented limits: 3 a second with a contact email, 1 without.
    public static TimeSpan OpenLibraryInterval(string contactEmail)
    {
        return contactEmail == null ? TimeSpan.FromSeconds(1) : TimeSpan.FromMilliseconds(334);
    }

    // Waits for this caller's turn.
    public async Task WaitTurn(CancellationToken token)
    {
        TimeSpan wait = Reserve();
        if (wait > TimeSpan.Zero)
        {
            await Task.Delay(wait, _time, token);
        }
    }

    // Claims the next free slot and returns how long until it arrives. A cancelled wait
    // leaves its slot unused, which only makes the pace more cautious.
    public TimeSpan Reserve()
    {
        TimeSpan wait;
        lock (_lock)
        {
            DateTimeOffset now = _time.GetUtcNow();
            DateTimeOffset slot = _nextSlot > now ? _nextSlot : now;
            _nextSlot = slot + _interval;
            wait = slot - now;
        }
        return wait;
    }
}

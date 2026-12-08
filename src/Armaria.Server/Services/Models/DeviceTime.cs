namespace Armaria.Server.Services.Models;

// When a change queued offline happened, by the device's clock:
// At is when it happened, SentAt the device's clock as it sends the queue. The server
// shifts At by the gap between SentAt and its own clock, so a device whose clock is wrong
// still lands in the right order. Both or neither; online writes send neither and are
// stamped on arrival. Unix milliseconds.
public sealed class DeviceTime
{
    public long? At { get; set; }
    public long? SentAt { get; set; }
}

using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

// Mark as finished ("finished") or Mark as unread ("unread").
[GaldrJsonSerializable]
public sealed class SetReadingStatusRequest
{
    public string Status { get; set; }
    // Queued offline: when it happened and when the queue was sent,
    // both Unix milliseconds by the device's clock. Both or neither; without them, now.
    public long? At { get; set; }
    public long? SentAt { get; set; }
}

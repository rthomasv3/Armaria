using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

// Start Over; without an edition, the most recently read one. Send {} for that.
[GaldrJsonSerializable]
public sealed class StartOverRequest
{
    public long? EditionId { get; set; }
    // Queued offline: when it happened and when the queue was sent,
    // both Unix milliseconds by the device's clock. Both or neither; without them, now.
    public long? At { get; set; }
    public long? SentAt { get; set; }
}

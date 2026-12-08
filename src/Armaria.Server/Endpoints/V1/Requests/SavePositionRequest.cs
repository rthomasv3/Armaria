using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

// A reading action's position in one edition (page turn, scroll, navigation). The server
// stamps the time (or corrects a queued one's) and takes the device from the session.
[GaldrJsonSerializable]
public sealed class SavePositionRequest
{
    public long FileId { get; set; }
    public int ResourceIndex { get; set; }
    public double Progression { get; set; }
    // "none" or "cfi".
    public string AnchorKind { get; set; }
    public string Anchor { get; set; }
    // Optional (web reader): its estimate of the file's characters of text, sharpened as more
    // chapters or pages load; books and PDFs, not comics.
    public long? TextLength { get; set; }
    // Optional (web reader): the user's reading speed, both or neither.
    public ReadingSpeedRequest ReadingSpeed { get; set; }
    // Queued offline: when it happened and when the queue was sent,
    // both Unix milliseconds by the device's clock. Both or neither; without them, now.
    public long? At { get; set; }
    public long? SentAt { get; set; }
}

[GaldrJsonSerializable]
public sealed class ReadingSpeedRequest
{
    // Characters of text a minute.
    public double? CharsPerMinute { get; set; }
    // Minutes of reading measured behind it.
    public double? Minutes { get; set; }
}

using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// A position in one edition.
[GaldrJsonSerializable]
public sealed class PositionResponse
{
    public long EditionId { get; set; }
    public long FileId { get; set; }
    public int ResourceIndex { get; set; }
    public double Progression { get; set; }
    // 0-1 through the file, computed by the server; null until a MOBI/AZW3 file has been
    // opened once. For display only, never for restoring.
    public double? TotalProgression { get; set; }
    // "none", "cfi" or "koreader_xpointer".
    public string AnchorKind { get; set; }
    public string Anchor { get; set; }
    public long ReadAt { get; set; }
    // The device it was read on ("Phone", "Kobo"); null once that device is removed.
    public string Device { get; set; }
    // Estimated minutes of reading left in the book at the user's speed; null until the
    // file has been opened in the web reader (its text length is known) or without a total.
    public double? MinutesLeft { get; set; }
}

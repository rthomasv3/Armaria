using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// A bookmark in one file.
[GaldrJsonSerializable]
public sealed class BookmarkResponse
{
    public long Id { get; set; }
    public long FileId { get; set; }
    public int ResourceIndex { get; set; }
    public double Progression { get; set; }
    // 0-1 through the file, computed by the server; null without a resource index. For
    // display only, never for going there.
    public double? TotalProgression { get; set; }
    // "none" or "cfi".
    public string AnchorKind { get; set; }
    public string Anchor { get; set; }
    // Null when the spot had no text.
    public string Snippet { get; set; }
    public long CreatedAt { get; set; }
}

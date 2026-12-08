using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

// A bookmark at the start of what's on screen, in the position shape, with the text there.
// The server stamps the time.
[GaldrJsonSerializable]
public sealed class AddBookmarkRequest
{
    public int ResourceIndex { get; set; }
    public double Progression { get; set; }
    // "none" or "cfi".
    public string AnchorKind { get; set; }
    public string Anchor { get; set; }
    // About the first 100 characters of text from the spot; empty or missing when there's none.
    public string Snippet { get; set; }
}

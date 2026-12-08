using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Models;

// A bookmark as the reader sends it: the start of what's on screen, in the position shape,
// and the text there.
public sealed class BookmarkEdit
{
    public int ResourceIndex { get; set; }
    public double Progression { get; set; }
    // Null when the request's kind isn't one the server knows.
    public AnchorKind? AnchorKind { get; set; }
    public string Anchor { get; set; }
    public string Snippet { get; set; }
}

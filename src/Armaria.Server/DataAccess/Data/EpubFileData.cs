using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// An EPUB file's bytes and chapters, for converting positions inside it.
public sealed class EpubFileData
{
    public string LibraryRoot { get; set; }
    public string RelativePath { get; set; }
    // Lowercase hex of the bytes as last scanned: chapters are cached under it.
    public string Sha256 { get; set; }
    // The spine items' zip entries, in reading order.
    public List<string> Chapters { get; } = new List<string>();
}

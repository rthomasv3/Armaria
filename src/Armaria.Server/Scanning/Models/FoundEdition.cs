using System.Collections.Generic;

namespace Armaria.Server.Scanning.Models;

public sealed class FoundEdition
{
    // "Standard", or the filename suffix: "Title - Collector's Edition.epub".
    public string Name { get; set; }
    // In the default-file order (EPUB, AZW3, MOBI, PDF), then by path. The first one's
    // metadata creates the book.
    public List<FoundFile> Files { get; set; } = new List<FoundFile>();
}

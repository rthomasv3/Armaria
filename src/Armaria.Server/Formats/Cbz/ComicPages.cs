using System.Collections.Generic;

namespace Armaria.Server.Formats.Cbz;

// What ComicInfo says about individual pages, by page index (the archive's page order).
public sealed class ComicPages
{
    public HashSet<int> DoublePages { get; } = new HashSet<int>();
    public int? FrontCover { get; set; }
}

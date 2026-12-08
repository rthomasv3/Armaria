using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// A library card's numbers for one user: books they can see, and a few of their covers
// (most recently added first) for the collage.
public sealed class LibraryStatsData
{
    public long LibraryId { get; set; }
    public int BookCount { get; set; }
    public List<string> CoverPublicIds { get; } = new List<string>();
}

using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// What a lookup found for one edition. Every value only fills a gap: an empty description,
// a book with no genres (or no tags), an edition field that's null, an edition without a
// cover. Anything already there is kept.
public sealed class LookupFillData
{
    public long EditionId { get; set; }
    // The matched record, remembered for Refresh.
    public string OpenLibraryKey { get; set; }
    public string Description { get; set; }
    public string Publisher { get; set; }
    public int? PublishedYear { get; set; }
    public int? PageCount { get; set; }
    public List<string> Genres { get; } = new List<string>();
    public List<string> Tags { get; } = new List<string>();
    // A downloaded cover whose original is already in covers/pending; its row is written
    // only if the edition still has no cover.
    public CoverData Cover { get; set; }
}

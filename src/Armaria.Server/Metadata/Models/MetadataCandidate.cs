using System.Collections.Generic;

namespace Armaria.Server.Metadata.Models;

// One Identify search result: a work with its best-matching edition, enough to recognise
// it. Applying it fetches the full record by EditionKey.
public sealed class MetadataCandidate
{
    public string EditionKey { get; set; }
    public string Title { get; set; }
    public string Subtitle { get; set; }
    public List<string> Authors { get; } = new List<string>();
    public int? PublishedYear { get; set; }
    public string Publisher { get; set; }
    public string Isbn { get; set; }
    // A small preview image straight from the source, or null.
    public string CoverPreviewUrl { get; set; }
}

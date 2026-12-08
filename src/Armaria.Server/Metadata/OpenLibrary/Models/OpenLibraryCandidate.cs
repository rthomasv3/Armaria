using System.Collections.Generic;

namespace Armaria.Server.Metadata.OpenLibrary.Models;

// A search.json result: a work and its best-matching edition.
public sealed class OpenLibraryCandidate
{
    public string EditionKey { get; set; }
    public string Title { get; set; }
    public string Subtitle { get; set; }
    public List<string> Authors { get; } = new List<string>();
    public int? PublishYear { get; set; }
    public string Publisher { get; set; }
    public List<string> Isbns { get; } = new List<string>();
    public long? CoverId { get; set; }
}

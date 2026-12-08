using System.Collections.Generic;

namespace Armaria.Server.Metadata.Models;

// One edition's record from a metadata source, mapped to our fields. Anything the source
// doesn't have is null or empty. Automatic lookups only fill gaps and never use the title,
// authors or series; Identify and Refresh replace the title too, and fill authors and
// series only when the book has none.
public sealed class MetadataMatch
{
    // The ISBN as it was asked for.
    public string Isbn { get; set; }

    // The source's own IDs ("/books/OL3418158M", "/works/OL5738148W"), for logs and Refresh.
    public string EditionKey { get; set; }
    public string WorkKey { get; set; }

    // From the edition record (a work's title can be in the original language).
    public string Title { get; set; }
    public string Subtitle { get; set; }

    // Every ISBN the edition record lists, 13-digit ones first.
    public List<string> Isbns { get; } = new List<string>();

    // Free text as the source writes it ("The Mistborn Saga #1").
    public string Series { get; set; }

    // The work's authors as the source names them (sometimes in the original script).
    public List<string> Authors { get; } = new List<string>();
    public List<MetadataContributor> Contributors { get; } = new List<MetadataContributor>();

    // Plain text, paragraphs separated by a blank line.
    public string Description { get; set; }

    public string Publisher { get; set; }
    public int? PublishYear { get; set; }
    public int? PageCount { get; set; }

    // Named genres from the source; they still go through the genre alias list.
    public List<string> Genres { get; } = new List<string>();

    // Plain subjects, which become genres or tags by the import rules (GenreList).
    public List<string> Subjects { get; } = new List<string>();

    // The original-size cover, or null when the source has none.
    public string CoverUrl { get; set; }
}

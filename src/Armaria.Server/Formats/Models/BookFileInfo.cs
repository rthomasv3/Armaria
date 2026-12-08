using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Formats.Models;

// Everything a format reader found in one file. Any field can be missing: the import
// fills gaps from the filename. A protected file still reports what it can (usually the
// title) so the DRM list can name it.
public sealed class BookFileInfo
{
    public FileFormat Format { get; set; }
    public FileProtection Protection { get; set; }

    public string Title { get; set; }
    public string Subtitle { get; set; }
    // From the file where given ("Return of the King, The"); otherwise derived at import.
    public string SortTitle { get; set; }
    // Plain text with paragraphs separated by blank lines (source HTML is converted).
    public string Description { get; set; }
    public string Publisher { get; set; }
    public int? PublishedYear { get; set; }
    // As given, e.g. "en" or "en-US".
    public string Language { get; set; }
    // Digits only (ISBN-13 or ISBN-10), checksum-validated.
    public string Isbn { get; set; }
    public int? PageCount { get; set; }

    public List<ContributorInfo> Contributors { get; } = new List<ContributorInfo>();
    public List<SeriesInfo> Series { get; } = new List<SeriesInfo>();
    // dc:subject / EXTH 105; split into genres and tags at import.
    public List<string> Subjects { get; } = new List<string>();
    // EPUB spine items or PDF pages. Empty for MOBI/AZW3 (reported by the client).
    public List<ResourceInfo> Resources { get; } = new List<ResourceInfo>();

    public CoverImage Cover { get; set; }

    // CBZ: ComicInfo's Series, Volume and Number, which the Comics naming convention falls back
    // on (Series isn't in the Series list above: a comic's series comes from its folder). Null
    // for other formats and for CBZs without a ComicInfo.xml.
    public ComicInfoNames Comic { get; set; }
    // CBZ: right-to-left when ComicInfo's Manga says YesAndRightToLeft; null otherwise.
    public ReadingDirection? ReadingDirection { get; set; }
}

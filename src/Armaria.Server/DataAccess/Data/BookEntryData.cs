using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// What a catalog entry needs beyond a book's summary (OPDS): its description, when it last
// changed, and the files the user can download, edition by edition.
public sealed class BookEntryData
{
    public long BookId { get; set; }
    public string Description { get; set; }
    // Unix milliseconds UTC.
    public long UpdatedAt { get; set; }
    // The files that are on disk, by edition, the readers' preferred format first.
    public List<EntryFileData> Files { get; } = new List<EntryFileData>();
}

public sealed class EntryFileData
{
    public long FileId { get; set; }
    public long EditionId { get; set; }
    public string EditionName { get; set; }
    public FileFormat Format { get; set; }
    // Its library's type: an EPUB in a Comics library is read by page.
    public LibraryType LibraryType { get; set; }
    public long SizeBytes { get; set; }
    // The resource index's length: the page count of a file read by page (OPDS page streaming).
    public int ResourceCount { get; set; }
    // While the book is in progress and its place is in this file: the page (0-based) and
    // when it was read (Unix ms). Feeds offer it as the page to resume streaming from.
    public int? LastReadPage { get; set; }
    public long? LastReadAt { get; set; }
}

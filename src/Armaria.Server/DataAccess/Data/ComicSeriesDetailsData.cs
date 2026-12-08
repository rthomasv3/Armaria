using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// A comic series page: its series editions (Standard first), each with its visible books
// in reading order, Specials last.
public sealed class ComicSeriesDetailsData
{
    public long Id { get; set; }
    public string Name { get; set; }
    public long LibraryId { get; set; }
    // The people who wrote its books, most books first.
    public List<PersonRefData> Authors { get; } = new List<PersonRefData>();
    public List<ComicSeriesEditionData> Editions { get; } = new List<ComicSeriesEditionData>();
}

public sealed class ComicSeriesEditionData
{
    public long Id { get; set; }
    public string Name { get; set; }
    // Set by hand on the series page; null = not set.
    public ReadingDirection? ReadingDirection { get; set; }
    public List<ComicBookData> Books { get; } = new List<ComicBookData>();
}

public sealed class ComicBookData
{
    public BookSummaryData Book { get; set; }
    public double? VolumeNumber { get; set; }
    public VolumeKind? VolumeKind { get; set; }
    public double? ChapterNumber { get; set; }
    // The first visible edition's.
    public int? PageCount { get; set; }
    // When this user last read it (Unix ms); null = never.
    public long? LastReadAt { get; set; }
}

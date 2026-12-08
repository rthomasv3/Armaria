using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// One series in a Comics library grid. Counted over the
// Standard series edition's numbered books (or, with none, every book in it).
public sealed class ComicSeriesTileData
{
    public long Id { get; set; }
    public string Name { get; set; }
    public int BookCount { get; set; }
    // What the count counts: "volume", "issue", "chapter", or "book" when mixed.
    public string Unit { get; set; }
    public int FinishedCount { get; set; }
    // A counted book is in progress or finished.
    public bool Started { get; set; }
    // Visible books in every series edition, Specials included: 1 = a series of one, shown
    // as its book.
    public int AllBooks { get; set; }
    // The first book in reading order: the tile's cover (and the book, for a series of one).
    public BookSummaryData First { get; set; }
}

public sealed class ComicSeriesPageData
{
    // Only on the first slice (offset 0).
    public int? Total { get; set; }
    public List<ComicSeriesTileData> Series { get; } = new List<ComicSeriesTileData>();
}

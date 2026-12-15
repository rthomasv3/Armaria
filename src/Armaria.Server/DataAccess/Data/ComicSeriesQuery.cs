namespace Armaria.Server.DataAccess.Data;

// A Comics library's series tiles: which, in what order, which slice.
public sealed class ComicSeriesQuery
{
    public long UserId { get; set; }
    public long LibraryId { get; set; }
    // Matches the series name or an author of one of its books (contains, ignoring case and
    // accents: NameFilter).
    public string Text { get; set; }
    // Series with a book in this genre / with this tag.
    public string Genre { get; set; }
    public string Tag { get; set; }
    public ComicSeriesSort Sort { get; set; }
    public bool Descending { get; set; }
    public int Offset { get; set; }
    public int Limit { get; set; }
}

public enum ComicSeriesSort
{
    Name,
    // The newest book added.
    Added,
    // The last time this user read a book of it; never-read series last.
    LastRead,
}

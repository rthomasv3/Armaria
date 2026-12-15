namespace Armaria.Server.DataAccess.Data;

// What to list: whose view, which books, in what order, which slice. Only books this
// user can see are ever listed.
public sealed class BookQuery
{
    public long UserId { get; set; }

    // Scope; none set = every library (Home's Recently Added).
    public long? LibraryId { get; set; }
    // Books with this person as an author, in any library.
    public long? AuthorId { get; set; }
    // Books in this series, or a series of the same name in another library.
    public long? SeriesId { get; set; }

    // Filters. Text matches the title, an author or a series (contains, ignoring case and
    // accents: NameFilter).
    public string Text { get; set; }
    public string Genre { get; set; }
    public string Tag { get; set; }
    // Also books whose files are all missing.
    public bool IncludeMissing { get; set; }

    public BookSort Sort { get; set; }
    public bool Descending { get; set; }
    public BookGrouping Group { get; set; }

    public int Offset { get; set; }
    public int Limit { get; set; }
}

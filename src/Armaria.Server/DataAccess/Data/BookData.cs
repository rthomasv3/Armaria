namespace Armaria.Server.DataAccess.Data;

public sealed class BookData
{
    public long Id { get; set; }
    public long LibraryId { get; set; }
    public string Title { get; set; }
    // "Return of the King, The"
    public string SortTitle { get; set; }
    public string Subtitle { get; set; }
    // Plain text, paragraphs separated by blank lines.
    public string Description { get; set; }
    // Comics: from ComicInfo Manga at import; null = not set.
    public ReadingDirection? ReadingDirection { get; set; }
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
}

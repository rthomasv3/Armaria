namespace Armaria.Server.DataAccess.Data;

// One bookmark: a spot a user saved by hand in one file, in the position shape
// progress uses.
public sealed class BookmarkData
{
    public long Id { get; set; }
    public long FileId { get; set; }
    // EPUB spine item, MOBI/AZW3 section, PDF page.
    public int ResourceIndex { get; set; }
    // 0-1 within the resource; always 0 for pages.
    public double Progression { get; set; }
    // 0-1 through the whole file, computed by the server; null without a resource index.
    public double? TotalProgression { get; set; }
    // None or Cfi; KOReader's bookmarks aren't synced.
    public AnchorKind AnchorKind { get; set; }
    public string Anchor { get; set; }
    // About the first 100 characters of text from the spot, taken when it was added; null
    // when there was none (a scanned page, a picture).
    public string Snippet { get; set; }
    public long CreatedAt { get; set; }
}

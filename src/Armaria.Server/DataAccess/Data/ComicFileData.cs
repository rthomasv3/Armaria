namespace Armaria.Server.DataAccess.Data;

// A comic file this user may read: where it is, what it is, and how to read it.
public sealed class ComicFileData
{
    public long StoredFileId { get; set; }
    public long EditionId { get; set; }
    // Pages as last scanned.
    public int PageCount { get; set; }
    public string LibraryRoot { get; set; }
    public string RelativePath { get; set; }
    public FileFormat Format { get; set; }
    // Its library's type: an EPUB has pages only in a Comics library.
    public LibraryType LibraryType { get; set; }
    // Lowercase hex of the bytes as last scanned: part of each page's ETag.
    public string Sha256 { get; set; }
    // The book's own direction, else its series edition's; null when neither is set (the
    // reader then uses the device setting).
    public ReadingDirection? ReadingDirection { get; set; }
}

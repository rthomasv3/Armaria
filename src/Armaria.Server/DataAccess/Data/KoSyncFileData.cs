namespace Armaria.Server.DataAccess.Data;

// The file a KOReader document id stands for, for one user: the stored file with that
// partial MD5.
public sealed class KoSyncFileData
{
    public long BookId { get; set; }
    public long EditionId { get; set; }
    public long FileId { get; set; }
    public FileFormat Format { get; set; }
    // Its library's type: an EPUB in a Comics library is read by page.
    public LibraryType LibraryType { get; set; }
    // The file's resource index length (EPUB spine items, PDF/CBZ pages); 0 when it has none
    // yet (MOBI before its first open in the web reader).
    public int ResourceCount { get; set; }
}

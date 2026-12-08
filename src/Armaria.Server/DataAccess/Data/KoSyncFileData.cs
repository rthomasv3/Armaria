namespace Armaria.Server.DataAccess.Data;

// The file a KOReader document id stands for, for one user: the stored file with that
// partial MD5, in an edition the user can see.
public sealed class KoSyncFileData
{
    public long BookId { get; set; }
    public long EditionId { get; set; }
    public long FileId { get; set; }
    public FileFormat Format { get; set; }
    // The file's resource index length (EPUB spine items, PDF/CBZ pages); 0 when it has none
    // yet (MOBI before its first open in the web reader).
    public int ResourceCount { get; set; }
}

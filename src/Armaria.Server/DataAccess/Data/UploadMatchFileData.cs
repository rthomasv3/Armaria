namespace Armaria.Server.DataAccess.Data;

// A stored file an upload is compared with, once per file row using it (and once, with no
// edition or book, when nothing uses it).
public sealed class UploadMatchFileData
{
    public long StoredFileId { get; set; }
    // Relative to the library root, '/'-separated.
    public string RelativePath { get; set; }
    // Null while present.
    public long? MissingSince { get; set; }

    // 0 when no file row uses the stored file; the properties below are unset then.
    public long FileId { get; set; }
    public FileFormat Format { get; set; }
    public long EditionId { get; set; }
    public string EditionName { get; set; }
    // Null = shared.
    public long? PrivateToUserId { get; set; }
    public long BookId { get; set; }
    public string BookTitle { get; set; }
}

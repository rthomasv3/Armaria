namespace Armaria.Server.DataAccess.Data;

// The bytes on disk, once per path. Several editions' files can point at one stored file.
public sealed class StoredFileData
{
    public long Id { get; set; }
    public long LibraryId { get; set; }
    // Relative to the library root, '/'-separated.
    public string RelativePath { get; set; }
    public string Sha256 { get; set; }
    public string KoreaderMd5 { get; set; }
    public long SizeBytes { get; set; }
    // File mtime, Unix milliseconds UTC: unchanged size + mtime means no rehash.
    public long ModifiedAt { get; set; }
    // Null while present.
    public long? MissingSince { get; set; }
    public long CreatedAt { get; set; }
    // Who added the file from the app; null for a file a scan found.
    public long? UploadedByUserId { get; set; }
}

namespace Armaria.Server.DataAccess.Data;

// A file this user may download: where it is and what it is.
public sealed class DownloadFileData
{
    public string LibraryRoot { get; set; }
    public string RelativePath { get; set; }
    public FileFormat Format { get; set; }
    public long SizeBytes { get; set; }
    // Lowercase hex of the bytes as last scanned: the download's ETag.
    public string Sha256 { get; set; }
}

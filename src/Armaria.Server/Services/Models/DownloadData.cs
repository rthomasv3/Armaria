namespace Armaria.Server.Services.Models;

// A book file ready to send.
public sealed class DownloadData
{
    public string FullPath { get; set; }
    // The name the browser saves it as: the file's own name on disk.
    public string FileName { get; set; }
    public string ContentType { get; set; }
    // The stored file's SHA-256: changes whenever the bytes do, so it's the ETag.
    public string Sha256 { get; set; }
}

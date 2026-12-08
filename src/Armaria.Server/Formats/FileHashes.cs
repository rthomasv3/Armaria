namespace Armaria.Server.Formats;

public sealed class FileHashes
{
    // Lowercase hex SHA-256 of the whole file: content identity (moves, duplicates).
    public string Sha256 { get; set; }
    // Lowercase hex KOReader partial MD5: how KOReader sync names a document.
    public string KoreaderMd5 { get; set; }
}

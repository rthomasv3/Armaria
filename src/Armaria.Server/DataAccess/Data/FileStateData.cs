namespace Armaria.Server.DataAccess.Data;

// Where a file stands now, for a device checking its downloads (GET /api/files/v1).
public sealed class FileStateData
{
    public long FileId { get; set; }
    public long BookId { get; set; }
    public long EditionId { get; set; }
    // The stored file's current hash: a download with another one is out of date.
    public string Sha256 { get; set; }
    // Gone from disk, but within the 7 days its rows are kept.
    public bool Missing { get; set; }
}

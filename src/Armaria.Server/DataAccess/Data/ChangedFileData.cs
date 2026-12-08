using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// A stored file whose bytes changed in place: new identity and resource index, same rows.
public sealed class ChangedFileData
{
    public long StoredFileId { get; set; }
    public string Sha256 { get; set; }
    public string KoreaderMd5 { get; set; }
    public long SizeBytes { get; set; }
    public long ModifiedAt { get; set; }
    public FileFormat Format { get; set; }
    public List<StoredFileResourceData> Resources { get; } = new List<StoredFileResourceData>();
}

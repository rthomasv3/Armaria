using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// A stored file as the scanner sees it: where it was, its bytes' identity, and every
// file row (edition and book) that uses it.
public sealed class ScannedFileData
{
    public long Id { get; set; }
    public string RelativePath { get; set; }
    public string Sha256 { get; set; }
    public long SizeBytes { get; set; }
    public long ModifiedAt { get; set; }
    public long? MissingSince { get; set; }
    public List<FileUseData> Uses { get; } = new List<FileUseData>();
}

using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// A file a position or resource list is written for, with what's needed to check the write
// and compute the total progression.
public sealed class ProgressFileData
{
    public long FileId { get; set; }
    public long EditionId { get; set; }
    public long StoredFileId { get; set; }
    public FileFormat Format { get; set; }
    // Its library's type: an EPUB in a Comics library is read by page.
    public LibraryType LibraryType { get; set; }
    // The resource index's sizes in order; empty when the file has none yet (MOBI/AZW3).
    public List<long> ResourceSizes { get; set; } = new List<long>();
}

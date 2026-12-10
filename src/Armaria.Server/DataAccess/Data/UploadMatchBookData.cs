using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// A book an upload might join: what it's called, who wrote it, and every file it has.
public sealed class UploadMatchBookData
{
    public long Id { get; set; }
    public long LibraryId { get; set; }
    public string Title { get; set; }
    // Contributors with the author role, in display order.
    public List<string> Authors { get; } = new List<string>();
    // Ordered by stored file, then file row.
    public List<UploadMatchFileData> Files { get; } = new List<UploadMatchFileData>();
}

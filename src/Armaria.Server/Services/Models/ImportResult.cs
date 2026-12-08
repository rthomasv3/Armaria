using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats;
using Armaria.Server.Formats.Models;

namespace Armaria.Server.Services.Models;

public sealed class ImportResult
{
    public ImportStatus Status { get; set; }
    // Why it wasn't imported, for the admin's unsupported/DRM lists.
    public string Problem { get; set; }
    // What the reader found (also set for Protected, which still reports its title).
    public BookFileInfo Info { get; set; }
    public FileHashes Hashes { get; set; }
    // The new rows. Null unless Imported.
    public ImportedIds Ids { get; set; }
}

using System.Threading;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Scanning.Models;

namespace Armaria.Server.Scanning;

public interface ILibraryScanner
{
    // One full scan of one library. Logs its own summary. Stops between files when stopping
    // is cancelled (status Cancelled): nothing is marked missing or removed then, and the
    // next scan picks up the rest. force: an empty folder is taken as it is, so every file
    // on record is marked missing, where a scan otherwise skips it as a share that's away.
    ScanSummary Scan(LibraryData library, CancellationToken stopping, bool force = false);
}

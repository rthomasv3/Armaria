using System.Threading;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Scanning.Models;

namespace Armaria.Server.Scanning;

public interface ILibraryScanner
{
    // One full scan of one library. Logs its own summary. Stops between files when stopping
    // is cancelled (status Cancelled): nothing is marked missing or removed then, and the
    // next scan picks up the rest.
    ScanSummary Scan(LibraryData library, CancellationToken stopping);
}

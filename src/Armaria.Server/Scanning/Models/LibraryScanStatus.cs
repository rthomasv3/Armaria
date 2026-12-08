namespace Armaria.Server.Scanning.Models;

public sealed class LibraryScanStatus
{
    public ScanState State { get; set; }
    // Null until a scan has finished since the server started.
    public LastScan LastScan { get; set; }
}

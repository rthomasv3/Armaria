namespace Armaria.Server.Scanning.Models;

public enum WalkStatus
{
    Complete,
    // The root folder isn't there (share offline or unmounted): skip the scan.
    RootMissing,
    // The root lists nothing at all, as an unmounted mount point does: skip the scan.
    RootEmpty,
    // A folder couldn't be listed: skip the scan, so nothing is wrongly marked missing.
    Failed,
    // Stopped part-way for shutdown: nothing marked missing or removed.
    Cancelled,
}

namespace Armaria.Server.Scanning.Models;

// What one scan of one library did.
public sealed class ScanSummary
{
    public WalkStatus Status { get; set; }
    public int Added { get; set; }
    public int Changed { get; set; }
    public int Moved { get; set; }
    // Imported fresh because their book or edition changed.
    public int Regrouped { get; set; }
    public int NowMissing { get; set; }
    public int Returned { get; set; }
    public int RemovedBooks { get; set; }
    // Missing for over 7 days, so removed for good.
    public int RemovedMissing { get; set; }
    // Unreadable files found (or changed) this scan; each was logged.
    public int Problems { get; set; }
    public long DurationMs { get; set; }
}

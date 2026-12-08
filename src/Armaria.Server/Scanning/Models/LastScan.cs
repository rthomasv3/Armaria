namespace Armaria.Server.Scanning.Models;

// The most recent finished scan of a library (kept in memory; a restart forgets it).
public sealed class LastScan
{
    // Unix milliseconds UTC.
    public long StartedAt { get; set; }
    public long FinishedAt { get; set; }
    public ScanSummary Summary { get; set; }
    // Set when the scan threw; Summary is then null.
    public string Error { get; set; }
}

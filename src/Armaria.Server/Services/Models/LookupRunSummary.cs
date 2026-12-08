namespace Armaria.Server.Services.Models;

// What one lookup run did, counted in editions.
public sealed class LookupRunSummary
{
    public int Retried { get; set; }
    public int Matched { get; set; }
    public int NotFound { get; set; }
    public int Failed { get; set; }
    // True when a whole batch failed (the source is probably down) and the run stopped,
    // leaving the rest pending for the next run.
    public bool SourceUnavailable { get; set; }

    public int Total => Matched + NotFound + Failed;
}

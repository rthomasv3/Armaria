namespace Armaria.Server.DataAccess.Data;

// A reading_status row: a user's status for one book.
public sealed class ReadingStateData
{
    public ReadingStatus Status { get; set; }
    // First reading or Start Over; null if never started (or marked finished unopened).
    public long? StartedAt { get; set; }
    // When the status last changed: for Finished, when it was finished.
    public long ChangedAt { get; set; }
}

namespace Armaria.Server.DataAccess.Data;

// How a progress or status write went.
public enum ProgressWrite
{
    Saved,
    // Older than what's stored (most recent reading wins), or than a Mark as unread.
    Stale,
    // Nothing to do: un-finishing a book that isn't finished.
    Unchanged,
}

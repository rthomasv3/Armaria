namespace Armaria.Server.DataAccess.Data;

// The reading_status.status column ('unread', 'in_progress', 'finished'). No row is also
// unread; an Unread row is Mark as unread, remembering when progress was cleared.
public enum ReadingStatus
{
    Unread,
    InProgress,
    Finished,
}

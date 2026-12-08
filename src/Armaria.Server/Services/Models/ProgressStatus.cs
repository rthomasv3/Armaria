namespace Armaria.Server.Services.Models;

public enum ProgressStatus
{
    Success,
    // No such book, edition or file, or none the user can see.
    NotFound,
    // The file isn't one of that edition's files.
    InvalidFile,
    // A progression outside 0-1 (or not 0 on a page), or a resource index past the file's end.
    InvalidPosition,
    // An unknown anchor kind, one the app may not write (KOReader's), or an anchor that
    // doesn't fit its kind.
    InvalidAnchor,
    // A text length on a comic (pictures, no text), or one out of range.
    InvalidTextLength,
    // A reading speed out of range.
    InvalidSpeed,
    // A device time with only one of its two times, a negative one, or At after SentAt.
    InvalidTime,
    // A status that can't be set directly (in progress: only reading or Start Over).
    InvalidStatus,
    // Older than what's stored (or than Mark as unread). Online writes are stamped on
    // arrival, so only ones queued offline, with a device time, can be stale.
    Stale,
    // Resource lists are only reported for MOBI and AZW3 files.
    NotSectioned,
    // An empty or too-long list, or a negative size.
    InvalidSizes,
    // The file already has a different resource list.
    ResourcesDiffer,
}

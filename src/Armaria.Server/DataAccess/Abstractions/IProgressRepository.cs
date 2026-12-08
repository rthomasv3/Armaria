using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess.Abstractions;

// Reading progress: positions per user per edition, and reading status per user per book.
// The status rules are applied inside each write's transaction, so they hold whoever
// calls: the app API, KOReader sync and the offline queue. Every write takes the time the
// reading or change happened, and anything older than what's stored loses (most recent wins).
public interface IProgressRepository
{
    // The user's status and positions for a book, positions only in editions they can see,
    // newest first, and their reading speed.
    BookProgressData Get(long bookId, long userId);

    // A file of one of the book's editions the user can see; null if there's none.
    ProgressFileData GetFile(long bookId, long fileId, long userId);

    // The file Start Over opens in an edition that has no position yet: a present file in
    // the best format for the browser (EPUB, AZW3, MOBI, PDF). With no edition given, the
    // book's first visible edition (the one the book page shows first). Null when the
    // edition isn't one of the book's or the user can't see it.
    ProgressFileData GetStartFile(long bookId, long? editionId, long userId);

    // Writes the user's position in its edition. A book with no status (or marked unread)
    // becomes in progress, started now; a finished book stays finished.
    ProgressWrite SavePosition(long userId, long bookId, PositionData position);

    // Mark as finished (the position stays) or Mark as unread (the book's positions in every
    // edition are deleted and an 'unread' row remembers when). Not for InProgress.
    ProgressWrite SetStatus(long userId, long bookId, ReadingStatus status, long at);

    // A finished book no longer finished (KOReader's Mark as reading): in progress at the
    // place it has, keeping when it was started, or unread when it has no place, since
    // "in progress" always has one. Positions are untouched. Unchanged when it isn't finished.
    ProgressWrite Unfinish(long userId, long bookId, long at);

    // Start Over: the position goes to the given start as the newest reading, and the book
    // is in progress, started again at that time.
    ProgressWrite StartOver(long userId, long bookId, PositionData start);

    // Stores a client-reported resource list (MOBI/AZW3 sections) for a file that has none.
    ResourceListWrite SaveResources(long storedFileId, IReadOnlyList<long> sizes);

    // The web reader's latest estimate of a book file's characters of text (it sharpens as
    // more chapters load, so the newest replaces the last).
    void SaveTextLength(long storedFileId, long textLength);

    // The user's reading speed; null until measured.
    ReadingSpeedData GetReadingSpeed(long userId);

    // Replaces the user's reading speed (the web reader keeps the running average).
    void SaveReadingSpeed(long userId, ReadingSpeedData speed);
}

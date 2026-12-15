using System.Collections.Generic;

namespace Armaria.Server.Live;

// Hints pushed to the web app over the live-updates WebSocket: tiny messages that say
// what changed, never the data; the app fetches it again over HTTP.
public interface ILiveHints
{
    // A library's scan state changed (queued, scanning or idle). Admins only, like the
    // scan status itself.
    void ScanChanged(long libraryId);

    // New books, books whose metadata, cover or files changed, and deleted books. Collected
    // for a moment and sent as one "books" hint, each user getting only the ids they can see
    // (deleted ones go to everyone: the book is gone, and ids are only numbers).
    void BooksAdded(params IEnumerable<long> bookIds);

    void BooksUpdated(params IEnumerable<long> bookIds);

    void BooksRemoved(params IEnumerable<long> bookIds);

    // A library was added, renamed, moved or removed (navigation, the Libraries page, and
    // every page showing books, since removing one removes its books).
    void LibrariesChanged();

    // A user's position or reading status for a book changed. Collected with the book
    // changes and sent as one "progress" hint to that user's connections only.
    // deviceId: the device a place save came from, which the hint names so a reader open on
    // that device knows the change is its own and needn't ask the server about it. Null for
    // every other change (a status), which a reader always asks about.
    void ProgressChanged(long userId, long bookId, long? deviceId = null);

    // The user was renamed or their role changed: their open apps fetch who they are again
    // ({"type":"account"}, sent at once), and scan hints follow the new role.
    void AccountChanged(long userId, bool admin);

    // Sessions of the user ended (deleted, or their password reset or changed): their live
    // connections close, except the kept session's, so open apps find out they're signed out.
    void SessionsEnded(long userId, long? keepSessionId = null);

    // A device was removed (Settings -> Devices): its live connections close, so the app on
    // it finds out it's signed out.
    void DeviceRemoved(long deviceId);
}

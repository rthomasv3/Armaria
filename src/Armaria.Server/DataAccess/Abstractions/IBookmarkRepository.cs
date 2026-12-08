using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess.Abstractions;

// Bookmarks per user per file. Whether the user may see the
// file is the service's check; these only ever touch the user's own rows.
public interface IBookmarkRepository
{
    // The user's bookmarks in a file, in book order (by place, then when added).
    List<BookmarkData> List(long fileId, long userId);

    // Stores a bookmark and returns it with its id. When the user already has one at that
    // exact spot (file, resource index, progression and anchor), returns that one instead,
    // with created false.
    (BookmarkData Stored, bool Created) Add(long userId, BookmarkData bookmark);

    // Removes one of the user's bookmarks in that file; false when there's no such one.
    bool Remove(long bookmarkId, long fileId, long userId);
}

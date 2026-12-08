using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// Bookmarks for the app API: per user,
// per file of a book the user can see. No live hint: the reader reloads them on open, on
// coming back and when its panel opens.
public interface IBookmarkService
{
    // The user's bookmarks in one of the book's files, in book order; null when the user
    // can't see that file.
    List<BookmarkData> List(long bookId, long fileId, UserData user);

    // Saves a bookmark, stamped now, with the server's total progression. Adding a spot the
    // user already has a bookmark at returns that one (a retry never makes a second).
    BookmarkResult Add(long bookId, long fileId, UserData user, BookmarkEdit edit);

    // Removes one of the user's bookmarks in that file.
    BookmarkStatus Remove(long bookId, long fileId, long bookmarkId, UserData user);
}

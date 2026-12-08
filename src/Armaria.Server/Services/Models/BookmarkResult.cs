using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Models;

public sealed class BookmarkResult
{
    public BookmarkStatus Status { get; set; }
    // The stored bookmark, on success.
    public BookmarkData Bookmark { get; set; }
    // False when the user already had a bookmark at that exact spot: Bookmark is that one.
    public bool Created { get; set; }
}

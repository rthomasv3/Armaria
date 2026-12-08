using System;
using System.Collections.Generic;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

// Checks bookmarks the way positions are checked (ProgressService.ValidatePlace) and gives
// them the same server-computed total progression. Whether the user can see the file comes
// from the progress repository's file lookup (a visible edition of that book).
public sealed class BookmarkService : IBookmarkService
{
    // The reader sends about 100 characters; room for a long word at the end, and a guard
    // against junk.
    public const int MaxSnippet = 300;

    private readonly IBookmarkRepository _bookmarks;
    private readonly IProgressRepository _progress;
    private readonly TimeProvider _time;

    public BookmarkService(IBookmarkRepository bookmarks, IProgressRepository progress, TimeProvider time)
    {
        _bookmarks = bookmarks;
        _progress = progress;
        _time = time;
    }

    public List<BookmarkData> List(long bookId, long fileId, UserData user)
    {
        ProgressFileData file = _progress.GetFile(bookId, fileId, user.Id);
        return file == null ? null : _bookmarks.List(file.FileId, user.Id);
    }

    public BookmarkResult Add(long bookId, long fileId, UserData user, BookmarkEdit edit)
    {
        BookmarkResult result = new BookmarkResult { Status = BookmarkStatus.NotFound };
        ProgressFileData file = _progress.GetFile(bookId, fileId, user.Id);
        if (file != null)
        {
            string snippet = string.IsNullOrWhiteSpace(edit.Snippet) ? null : edit.Snippet.Trim();
            result.Status = ToStatus(ProgressService.ValidatePlace(file, edit.ResourceIndex, edit.Progression, edit.AnchorKind, edit.Anchor));
            if (result.Status == BookmarkStatus.Success && snippet != null && snippet.Length > MaxSnippet)
            {
                result.Status = BookmarkStatus.InvalidSnippet;
            }
            if (result.Status == BookmarkStatus.Success)
            {
                BookmarkData bookmark = new BookmarkData
                {
                    FileId = file.FileId,
                    ResourceIndex = edit.ResourceIndex,
                    Progression = edit.Progression,
                    TotalProgression = ProgressService.TotalProgression(file, edit.ResourceIndex, edit.Progression),
                    AnchorKind = edit.AnchorKind.Value,
                    Anchor = edit.AnchorKind == AnchorKind.None ? null : edit.Anchor,
                    Snippet = snippet,
                    CreatedAt = _time.GetUtcNow().ToUnixTimeMilliseconds(),
                };
                (result.Bookmark, result.Created) = _bookmarks.Add(user.Id, bookmark);
            }
        }
        return result;
    }

    public BookmarkStatus Remove(long bookId, long fileId, long bookmarkId, UserData user)
    {
        ProgressFileData file = _progress.GetFile(bookId, fileId, user.Id);
        return file != null && _bookmarks.Remove(bookmarkId, file.FileId, user.Id) ? BookmarkStatus.Success : BookmarkStatus.NotFound;
    }

    private static BookmarkStatus ToStatus(ProgressStatus status)
    {
        return status switch
        {
            ProgressStatus.Success => BookmarkStatus.Success,
            ProgressStatus.InvalidPosition => BookmarkStatus.InvalidPosition,
            _ => BookmarkStatus.InvalidAnchor,
        };
    }
}

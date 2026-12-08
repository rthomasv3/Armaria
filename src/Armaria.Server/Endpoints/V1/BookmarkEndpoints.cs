using System.Collections.Generic;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.V1;

// Bookmarks, under the file they were made in: an anchor only works in its file, so each
// file has its own list.
public static class BookmarkEndpoints
{
    public static void MapBookmarkEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/books/v1/{id:long}/files/{fileId:long}/bookmarks");
        group.MapGet("", ListBookmarks);
        group.MapPost("", AddBookmark);
        group.MapDelete("/{bookmarkId:long}", RemoveBookmark);
    }

    // GET /api/books/v1/{id}/files/{fileId}/bookmarks - the user's bookmarks in book order.
    public static IResult ListBookmarks(long id, long fileId, IBookmarkService bookmarks, CurrentSession current)
    {
        List<BookmarkData> list = bookmarks.List(id, fileId, current.User);
        IResult result;
        if (list == null)
        {
            result = ApiProblems.NotFound();
        }
        else
        {
            ListBookmarksResponse response = new ListBookmarksResponse { Bookmarks = new List<BookmarkResponse>() };
            foreach (BookmarkData bookmark in list)
            {
                response.Bookmarks.Add(ToResponse(bookmark));
            }
            result = Results.Ok(response);
        }
        return result;
    }

    // POST /api/books/v1/{id}/files/{fileId}/bookmarks - 201 with the stored bookmark, or 200
    // with the one already at that exact spot (so sending an add again is safe).
    public static IResult AddBookmark(long id, long fileId, AddBookmarkRequest request, IBookmarkService bookmarks, CurrentSession current)
    {
        BookmarkEdit edit = new BookmarkEdit
        {
            ResourceIndex = request.ResourceIndex,
            Progression = request.Progression,
            AnchorKind = request.AnchorKind switch
            {
                "none" => AnchorKind.None,
                "cfi" => AnchorKind.Cfi,
                _ => null,
            },
            Anchor = request.Anchor,
            Snippet = request.Snippet,
        };
        BookmarkResult outcome = bookmarks.Add(id, fileId, current.User, edit);
        IResult result;
        switch (outcome.Status)
        {
            case BookmarkStatus.Success:
                result = outcome.Created
                    ? Results.Created($"/api/books/v1/{id}/files/{fileId}/bookmarks/{outcome.Bookmark.Id}", ToResponse(outcome.Bookmark))
                    : Results.Ok(ToResponse(outcome.Bookmark));
                break;
            case BookmarkStatus.InvalidPosition:
                result = Invalid("invalid-position",
                    "The resource index must be within the file, and the progression between 0 and 1 (0 on a page).");
                break;
            case BookmarkStatus.InvalidAnchor:
                result = Invalid("invalid-anchor", "The anchor kind is none (no anchor) or cfi (an epubcfi(...) for books, not pages).");
                break;
            case BookmarkStatus.InvalidSnippet:
                result = Invalid("invalid-snippet", $"The snippet is at most {BookmarkService.MaxSnippet} characters.");
                break;
            default:
                result = ApiProblems.NotFound();
                break;
        }
        return result;
    }

    // DELETE /api/books/v1/{id}/files/{fileId}/bookmarks/{bookmarkId} - 204.
    public static IResult RemoveBookmark(long id, long fileId, long bookmarkId, IBookmarkService bookmarks, CurrentSession current)
    {
        return bookmarks.Remove(id, fileId, bookmarkId, current.User) == BookmarkStatus.Success
            ? Results.NoContent()
            : ApiProblems.NotFound();
    }

    private static BookmarkResponse ToResponse(BookmarkData bookmark)
    {
        return new BookmarkResponse
        {
            Id = bookmark.Id,
            FileId = bookmark.FileId,
            ResourceIndex = bookmark.ResourceIndex,
            Progression = bookmark.Progression,
            TotalProgression = bookmark.TotalProgression,
            AnchorKind = ProgressRepository.AnchorKindToDbValue(bookmark.AnchorKind),
            Anchor = bookmark.Anchor,
            Snippet = bookmark.Snippet,
            CreatedAt = bookmark.CreatedAt,
        };
    }

    private static IResult Invalid(string code, string detail)
    {
        return ApiProblems.Create(StatusCodes.Status400BadRequest, code, detail);
    }
}

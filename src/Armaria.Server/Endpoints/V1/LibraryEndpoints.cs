using System.Collections.Generic;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Scanning;
using Armaria.Server.Scanning.Models;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.V1;

public static class LibraryEndpoints
{
    public static void MapLibraryEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/libraries/v1");
        group.MapGet("", ListLibraries);
        group.MapGet("/{id:long}/facets", GetFacets);
        group.MapGet("/{id:long}/series", ListComicSeries);
        group.MapGet("/folders", ListFolders).RequirePermission(Permission.ManageLibraries);
        group.MapGet("/{id:long}", GetLibrary).RequirePermission(Permission.ManageLibraries);
        group.MapPost("", CreateLibrary).RequirePermission(Permission.ManageLibraries);
        group.MapPut("/{id:long}", UpdateLibrary).RequirePermission(Permission.ManageLibraries);
        group.MapDelete("/{id:long}", DeleteLibrary).RequirePermission(Permission.ManageLibraries);
        group.MapGet("/{id:long}/scan", GetScan).RequirePermission(Permission.ManageLibraries);
        group.MapPost("/{id:long}/scan", StartScan).RequirePermission(Permission.ManageLibraries);
    }

    // GET /api/libraries/v1 - every signed-in user; no server paths. Each library comes
    // with the user's book count and a few covers for its card.
    public static IResult ListLibraries(ILibraryService libraries, IBookService books, CurrentSession current)
    {
        Dictionary<long, LibraryStatsData> stats = new Dictionary<long, LibraryStatsData>();
        foreach (LibraryStatsData item in books.GetLibraryStats(current.User))
        {
            stats[item.LibraryId] = item;
        }

        List<LibraryResponse> items = new List<LibraryResponse>();
        foreach (LibraryData library in libraries.ListLibraries())
        {
            LibraryResponse response = ToResponse(library);
            stats.TryGetValue(library.Id, out LibraryStatsData counts);
            response.BookCount = counts?.BookCount ?? 0;
            response.CoverUrls = new List<string>();
            foreach (string publicId in counts?.CoverPublicIds ?? new List<string>())
            {
                response.CoverUrls.Add(CoverEndpoints.Url(publicId, CoverSize.Small));
            }
            items.Add(response);
        }

        IResult result = Results.Ok(new ListLibrariesResponse { Libraries = items });
        return result;
    }

    // GET /api/libraries/v1/{id}/series - a Comics library's grid: one tile per series,
    // filtered by q (series or author), genre and tag, sorted
    // by name (default), added or read, one slice (offset, limit 1-500, default 100). 404
    // when there's no such Comics library.
    public static IResult ListComicSeries([AsParameters] ListComicSeriesRequest request, IComicService comics, CurrentSession current)
    {
        IResult result;
        string problem = null;
        ComicSeriesQuery query = new ComicSeriesQuery
        {
            LibraryId = request.Id,
            Text = request.Q,
            Genre = request.Genre,
            Tag = request.Tag,
            Offset = request.Offset ?? 0,
            Limit = request.Limit ?? 100,
        };
        switch (request.Sort ?? "name")
        {
            case "name": query.Sort = ComicSeriesSort.Name; break;
            case "added": query.Sort = ComicSeriesSort.Added; break;
            case "read": query.Sort = ComicSeriesSort.LastRead; break;
            default: problem = "sort must be name, added or read."; break;
        }
        switch (request.Order ?? "asc")
        {
            case "asc": query.Descending = false; break;
            case "desc": query.Descending = true; break;
            default: problem ??= "order must be asc or desc."; break;
        }
        if (query.Offset < 0 || query.Limit < 1 || query.Limit > 500)
        {
            problem ??= "offset must be 0 or more, and limit 1 to 500.";
        }

        ComicSeriesPageData page = problem == null ? comics.ListSeries(query, current.User) : null;
        if (problem != null)
        {
            result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-query", problem);
        }
        else if (page == null)
        {
            result = ApiProblems.NotFound();
        }
        else
        {
            result = Results.Ok(new ListComicSeriesResponse { Total = page.Total, Series = page.Series.ConvertAll(ComicMapping.ToTile) });
        }
        return result;
    }

    // GET /api/libraries/v1/{id}/facets - every signed-in user: the genres and tags in the
    // library's books they can see, with counts, for the library page's filters.
    public static IResult GetFacets(long id, IBookService books, CurrentSession current)
    {
        LibraryFacetsData facets = books.GetFacets(id, current.User);
        IResult result = facets == null
            ? ApiProblems.NotFound()
            : Results.Ok(new LibraryFacetsResponse { Genres = ToFacets(facets.Genres), Tags = ToFacets(facets.Tags) });
        return result;
    }

    // GET /api/libraries/v1/folders?path= - a folder's subfolders, for Add library's
    // folder browser. Admins only; any folder on the server.
    public static IResult ListFolders([AsParameters] ListFoldersRequest request, ILibraryService libraries)
    {
        IResult result;
        FolderListing listing = libraries.ListFolders(request.Path);
        switch (listing.Status)
        {
            case FolderListStatus.Success:
                List<FolderResponse> folders = new List<FolderResponse>();
                foreach (string name in listing.Folders)
                {
                    folders.Add(new FolderResponse { Name = name, Path = System.IO.Path.Join(listing.Path, name) });
                }
                result = Results.Ok(new FolderListResponse { Path = listing.Path, Parent = listing.Parent, Folders = folders });
                break;
            case FolderListStatus.InvalidPath:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-path",
                    "The folder must be an absolute path, like /library/Books.");
                break;
            case FolderListStatus.NotFound:
                result = ApiProblems.Create(StatusCodes.Status404NotFound, "folder-not-found", "That folder doesn't exist on the server.");
                break;
            default:
                result = ApiProblems.Create(StatusCodes.Status403Forbidden, "folder-unreadable",
                    "The server can't open that folder (check its permissions, or whether the share is mounted).");
                break;
        }
        return result;
    }

    // GET /api/libraries/v1/{id} - admin view, with the root path.
    public static IResult GetLibrary(long id, ILibraryService libraries)
    {
        LibraryData library = libraries.GetLibrary(id);
        IResult result = library == null ? ApiProblems.NotFound() : Results.Ok(ToDetailsResponse(library));
        return result;
    }

    // POST /api/libraries/v1
    public static IResult CreateLibrary(CreateLibraryRequest request, ILibraryService libraries)
    {
        IResult result;
        LibraryType? type = ParseType(request.Type);
        if (type == null)
        {
            result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-library-type",
                "The library type must be \"books\" or \"comics\".");
        }
        else
        {
            LibraryResult outcome = libraries.CreateLibrary(request.Name, request.RootPath, type.Value);
            result = outcome.Status == LibraryStatus.Success
                ? Results.Created($"/api/libraries/v1/{outcome.Library.Id}", ToDetailsResponse(outcome.Library))
                : ToProblem(outcome.Status);
        }
        return result;
    }

    // PUT /api/libraries/v1/{id} - name and root path; the type is fixed.
    public static IResult UpdateLibrary(long id, UpdateLibraryRequest request, ILibraryService libraries)
    {
        LibraryResult outcome = libraries.UpdateLibrary(id, request.Name, request.RootPath);
        IResult result = outcome.Status == LibraryStatus.Success
            ? Results.Ok(ToDetailsResponse(outcome.Library))
            : ToProblem(outcome.Status);
        return result;
    }

    // DELETE /api/libraries/v1/{id} - database only; files on disk are untouched.
    public static IResult DeleteLibrary(long id, ILibraryService libraries)
    {
        IResult result = libraries.DeleteLibrary(id) ? Results.NoContent() : ApiProblems.NotFound();
        return result;
    }

    // GET /api/libraries/v1/{id}/scan - whether it's scanning, and how the last scan went.
    public static IResult GetScan(long id, ILibraryService libraries, IScanQueue scans, IChangeMonitor changes)
    {
        IResult result = libraries.GetLibrary(id) == null
            ? ApiProblems.NotFound()
            : Results.Ok(ToScanResponse(scans.GetStatus(id), changes.GetChangeDetection(id)));
        return result;
    }

    // POST /api/libraries/v1/{id}/scan - the Scan button. Queues a scan (or a single
    // follow-up when one is running) and answers right away.
    public static IResult StartScan(long id, ILibraryService libraries, IScanQueue scans, IChangeMonitor changes)
    {
        IResult result = ApiProblems.NotFound();
        if (libraries.GetLibrary(id) != null)
        {
            scans.Request(id, "Scan button");
            result = Results.Accepted($"/api/libraries/v1/{id}/scan", ToScanResponse(scans.GetStatus(id), changes.GetChangeDetection(id)));
        }
        return result;
    }

    private static ScanStatusResponse ToScanResponse(LibraryScanStatus status, ChangeDetection detection)
    {
        ScanStatusResponse response = new ScanStatusResponse
        {
            State = status.State switch
            {
                ScanState.Queued => "queued",
                ScanState.Scanning => "scanning",
                _ => "idle",
            },
            ChangeDetection = detection switch
            {
                ChangeDetection.Watcher => "watcher",
                ChangeDetection.Listing => "listing",
                _ => "none",
            },
        };
        LastScan last = status.LastScan;
        if (last != null)
        {
            ScanSummary summary = last.Summary ?? new ScanSummary();
            response.LastScan = new LastScanResponse
            {
                StartedAt = last.StartedAt,
                FinishedAt = last.FinishedAt,
                Result = last.Error != null ? "error" : summary.Status switch
                {
                    WalkStatus.RootMissing => "root-missing",
                    WalkStatus.RootEmpty => "root-empty",
                    WalkStatus.Failed => "listing-failed",
                    WalkStatus.Cancelled => "cancelled",
                    _ => "complete",
                },
                Added = summary.Added,
                Changed = summary.Changed,
                Moved = summary.Moved,
                Regrouped = summary.Regrouped,
                NowMissing = summary.NowMissing,
                Returned = summary.Returned,
                RemovedBooks = summary.RemovedBooks,
                RemovedMissing = summary.RemovedMissing,
                Problems = summary.Problems,
            };
        }
        return response;
    }

    private static IResult ToProblem(LibraryStatus status)
    {
        IResult result;
        switch (status)
        {
            case LibraryStatus.NotFound:
                result = ApiProblems.NotFound();
                break;
            case LibraryStatus.InvalidName:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-library-name",
                    "Library names need 1 to 100 characters.");
                break;
            case LibraryStatus.NameTaken:
                result = ApiProblems.Create(StatusCodes.Status409Conflict, "library-name-taken",
                    "Another library already has that name.");
                break;
            case LibraryStatus.InvalidRootPath:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-root-path",
                    "The folder must be an absolute path, like /library/Books.");
                break;
            case LibraryStatus.RootNotFound:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "root-not-found",
                    "That folder doesn't exist on the server.");
                break;
            default:
                result = ApiProblems.Create(StatusCodes.Status409Conflict, "root-overlaps",
                    "That folder is, contains, or is inside another library's folder or the server's data folder.");
                break;
        }
        return result;
    }

    private static LibraryType? ParseType(string type)
    {
        LibraryType? parsed = null;
        if (type == "books")
        {
            parsed = LibraryType.Books;
        }
        else if (type == "comics")
        {
            parsed = LibraryType.Comics;
        }
        return parsed;
    }

    private static string TypeName(LibraryType type)
    {
        return type == LibraryType.Comics ? "comics" : "books";
    }

    private static LibraryResponse ToResponse(LibraryData library)
    {
        return new LibraryResponse
        {
            Id = library.Id,
            Name = library.Name,
            Type = TypeName(library.Type),
        };
    }

    private static LibraryDetailsResponse ToDetailsResponse(LibraryData library)
    {
        return new LibraryDetailsResponse
        {
            Id = library.Id,
            Name = library.Name,
            Type = TypeName(library.Type),
            RootPath = library.RootPath,
            CreatedAt = library.CreatedAt,
        };
    }

    private static List<FacetResponse> ToFacets(List<FacetData> facets)
    {
        List<FacetResponse> items = new List<FacetResponse>();
        foreach (FacetData facet in facets)
        {
            items.Add(new FacetResponse { Name = facet.Name, Count = facet.Count });
        }
        return items;
    }
}

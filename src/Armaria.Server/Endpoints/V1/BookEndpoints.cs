using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Net.Http.Headers;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Metadata.Models;
using Armaria.Server.Scanning;
using Armaria.Server.Services;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.V1;

public static class BookEndpoints
{
    public static void MapBookEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/books/v1");
        group.MapGet("", ListBooks);
        group.MapGet("/groups", ListGroups);
        group.MapGet("/discover", Discover);
        group.MapGet("/continue-reading", ContinueReading);
        group.MapGet("/next-in-series", NextInSeries);
        group.MapGet("/read-again", ReadAgain);
        group.MapGet("/{id:long}", GetBook);
        group.MapGet("/{id:long}/files/{fileId:long}/download", DownloadFile);
        group.MapGet("/{id:long}/files/{fileId:long}/pages", ListComicPages);
        group.MapGet("/{id:long}/files/{fileId:long}/pages/{n:int}", GetComicPage);
        group.MapPut("/{id:long}", UpdateBook).RequirePermission(Permission.EditMetadata);
        group.MapPut("/{id:long}/editions/{editionId:long}", UpdateEdition).RequirePermission(Permission.EditMetadata);
        group.MapGet("/{id:long}/identify", SearchCandidates).RequirePermission(Permission.EditMetadata);
        group.MapPost("/{id:long}/identify", Identify).RequirePermission(Permission.EditMetadata);
        group.MapPost("/{id:long}/refresh", Refresh).RequirePermission(Permission.EditMetadata);
    }

    // Page sizes the grid may ask for.
    private const int DefaultLimit = 100;
    private const int MaxLimit = 500;
    private const int DefaultDiscover = 20;
    private const int MaxDiscover = 100;

    // GET /api/books/v1 - one page of books the signed-in user can see: a library (or an
    // author's or series' books in every library, or every library), filtered, sorted and
    // optionally grouped (rows are then (group, book) pairs). See ListBooksRequest.
    public static IResult ListBooks([AsParameters] ListBooksRequest request, IBookService books, CurrentSession current)
    {
        return request.Ids != null ? ListByIds(request.Ids, books, current) : ListPage(request, books, current);
    }

    private static IResult ListByIds(string ids, IBookService books, CurrentSession current)
    {
        IResult result;
        List<long> parsed = new List<long>();
        bool valid = true;
        foreach (string part in ids.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            valid &= long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out long id);
            parsed.Add(id);
        }
        if (!valid || parsed.Count > MaxLimit)
        {
            result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-query", $"ids must be up to {MaxLimit} book ids, separated by commas.");
        }
        else
        {
            List<BookSummaryData> found = books.ListByIds(parsed, current.User);
            result = Results.Ok(new ListBooksResponse { Total = found.Count, Books = ToSummaries(found) });
        }
        return result;
    }

    private static IResult ListPage(ListBooksRequest request, IBookService books, CurrentSession current)
    {
        IResult result;
        BookQuery query = ToQuery(request.LibraryId, request.AuthorId, request.SeriesId, request.Q, request.Genre, request.Tag,
            request.IncludeMissing, request.Sort, request.Order, request.Group, out string problem);
        int offset = request.Offset ?? 0;
        int limit = request.Limit ?? DefaultLimit;
        if (problem == null && (offset < 0 || limit < 1 || limit > MaxLimit))
        {
            problem = $"offset must be 0 or more, and limit 1 to {MaxLimit}.";
        }

        if (problem != null)
        {
            result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-query", problem);
        }
        else
        {
            query.Offset = offset;
            query.Limit = limit;
            BookPageData page = books.ListBooks(query, current.User);
            result = page == null
                ? ApiProblems.NotFound()
                : Results.Ok(new ListBooksResponse { Total = page.Total, Books = ToSummaries(page.Books) });
        }
        return result;
    }

    // GET /api/books/v1/groups - a grouped listing's groups in order, with counts, so the
    // grid knows its full height before fetching rows. Same parameters as ListBooks less
    // paging; group must be series, author or genre.
    public static IResult ListGroups([AsParameters] ListBookGroupsRequest request, IBookService books, CurrentSession current)
    {
        IResult result;
        BookQuery query = ToQuery(request.LibraryId, request.AuthorId, request.SeriesId, request.Q, request.Genre, request.Tag,
            request.IncludeMissing, request.Sort, request.Order, request.Group, out string problem);
        if (problem == null && query.Group == BookGrouping.None)
        {
            problem = "group must be series, author or genre.";
        }

        if (problem != null)
        {
            result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-query", problem);
        }
        else
        {
            BookGroupsData groups = books.ListGroups(query, current.User);
            if (groups == null)
            {
                result = ApiProblems.NotFound();
            }
            else
            {
                List<BookGroupResponse> items = new List<BookGroupResponse>();
                foreach (BookGroupData group in groups.Groups)
                {
                    items.Add(new BookGroupResponse { Key = group.Key, Id = group.Id, Name = group.Name, Count = group.Count });
                }
                result = Results.Ok(new ListBookGroupsResponse { Total = groups.Total, Groups = items });
            }
        }
        return result;
    }

    // GET /api/books/v1/discover?limit=20 - Home's Discover row: random books the user
    // hasn't started or finished, from every library. Different on every call.
    public static IResult Discover([AsParameters] DiscoverRequest request, IBookService books, CurrentSession current)
    {
        return HomeRow(request, limit => books.Discover(current.User, limit));
    }

    // GET /api/books/v1/continue-reading?limit=20 - books in progress, read most recently first.
    public static IResult ContinueReading([AsParameters] DiscoverRequest request, IBookService books, CurrentSession current)
    {
        return HomeRow(request, limit => books.ContinueReading(current.User, limit));
    }

    // GET /api/books/v1/next-in-series?limit=20 - the next unread book of each series with a
    // finished one, the most recent finish first.
    public static IResult NextInSeries([AsParameters] DiscoverRequest request, IBookService books, CurrentSession current)
    {
        return HomeRow(request, limit => books.NextInSeries(current.User, limit));
    }

    // GET /api/books/v1/read-again?limit=20 - finished books, finished longest ago first.
    public static IResult ReadAgain([AsParameters] DiscoverRequest request, IBookService books, CurrentSession current)
    {
        return HomeRow(request, limit => books.ReadAgain(current.User, limit));
    }

    // A Home row: { total, books } (the listing's shape), limit 1 to 100 (default 20).
    private static IResult HomeRow(DiscoverRequest request, Func<int, List<BookSummaryData>> load)
    {
        IResult result;
        int limit = request.Limit ?? DefaultDiscover;
        if (limit < 1 || limit > MaxDiscover)
        {
            result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-query", $"limit must be 1 to {MaxDiscover}.");
        }
        else
        {
            List<BookSummaryData> found = load(limit);
            result = Results.Ok(new ListBooksResponse { Total = found.Count, Books = ToSummaries(found) });
        }
        return result;
    }

    // GET /api/books/v1/{id}/files/{fileId}/download - the file itself, named as on disk.
    // 404 unless the user can see the book and the file is there. The ETag is the
    // file's SHA-256 and the browser must revalidate (no-cache), so the reader opening a
    // book again gets a 304 with no body, and a file changed on disk is never served stale.
    public static IResult DownloadFile(long id, long fileId, IBookService books, CurrentSession current, HttpContext context)
    {
        DownloadData file = books.GetDownload(id, fileId, current.User);
        IResult result = ApiProblems.NotFound();
        if (file != null)
        {
            context.Response.Headers.CacheControl = "private, no-cache";
            result = Results.File(file.FullPath, file.ContentType, file.FileName,
                entityTag: new EntityTagHeaderValue($"\"{file.Sha256}\""), enableRangeProcessing: true);
        }
        return result;
    }

    // GET /api/books/v1/{id}/files/{fileId}/pages - a CBZ's pages (size, spread) and its
    // reading direction. 404 unless the user can see the book and it's a CBZ on disk.
    public static IResult ListComicPages(long id, long fileId, IComicPageService comics, CurrentSession current)
    {
        IResult result = ApiProblems.NotFound();
        ComicPagesData found = comics.ListPages(id, fileId, current.User);
        if (found != null)
        {
            List<ComicPageResponse> pages = new List<ComicPageResponse>();
            foreach (ComicPageData page in found.Pages)
            {
                pages.Add(new ComicPageResponse { Entry = page.EntryName, Width = page.Width, Height = page.Height, DoublePage = page.DoublePage });
            }
            result = Results.Ok(new ComicPagesResponse
            {
                ReadingDirection = ImportRepository.ReadingDirectionToDbValue(found.ReadingDirection),
                Pages = pages,
            });
        }
        return result;
    }

    // GET /api/books/v1/{id}/files/{fileId}/pages/{n}?width= - page n (zero-based) as image
    // bytes: the original, or with a width, shrunk to the next step up as WebP (never
    // upscaled). Revalidated like downloads: the ETag is the file's hash, the page and the
    // step, so reopening a comic costs a 304 per page and never opens the zip.
    public static IResult GetComicPage(long id, long fileId, int n, int? width, IComicPageService comics, CurrentSession current,
        HttpContext context)
    {
        IResult result;
        ComicPageSource page = width <= 0 ? null : comics.FindPage(id, fileId, n, width, current.User);
        if (width <= 0)
        {
            result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-width", "width must be 1 or more pixels.");
        }
        else if (page == null)
        {
            result = ApiProblems.NotFound();
        }
        else
        {
            EntityTagHeaderValue tag = new EntityTagHeaderValue(page.ETag);
            context.Response.Headers.CacheControl = "private, no-cache";
            if (Matches(context.Request.GetTypedHeaders().IfNoneMatch, tag))
            {
                context.Response.Headers.ETag = page.ETag;
                result = Results.StatusCode(StatusCodes.Status304NotModified);
            }
            else
            {
                ComicPageImage image = comics.ReadPage(page);
                result = image == null ? ApiProblems.NotFound() : Results.Bytes(image.Data, image.ContentType, entityTag: tag);
            }
        }
        return result;
    }

    internal static bool Matches(IList<EntityTagHeaderValue> ifNoneMatch, EntityTagHeaderValue tag)
    {
        bool matches = false;
        foreach (EntityTagHeaderValue candidate in ifNoneMatch ?? new List<EntityTagHeaderValue>())
        {
            matches = matches || candidate.Equals(EntityTagHeaderValue.Any) || candidate.Compare(tag, useStrongComparison: false);
        }
        return matches;
    }

    // The listing parameters shared by ListBooks and ListGroups. problem is set (and the
    // query unusable) when a value isn't one of the allowed ones.
    internal static BookQuery ToQuery(long? libraryId, long? authorId, long? seriesId, string text, string genre, string tag,
        bool? includeMissing, string sort, string order, string group, out string problem)
    {
        problem = null;
        BookQuery query = new BookQuery
        {
            LibraryId = libraryId,
            AuthorId = authorId,
            SeriesId = seriesId,
            Text = text,
            Genre = genre,
            Tag = tag,
            IncludeMissing = includeMissing == true,
        };

        switch (sort ?? "title")
        {
            case "title": query.Sort = BookSort.Title; break;
            case "author": query.Sort = BookSort.Author; break;
            case "published": query.Sort = BookSort.Published; break;
            case "added": query.Sort = BookSort.Added; break;
            case "series": query.Sort = BookSort.Series; break;
            case "read": query.Sort = BookSort.LastRead; break;
            default: problem = "sort must be title, author, published, added, series or read."; break;
        }
        switch (order ?? "asc")
        {
            case "asc": query.Descending = false; break;
            case "desc": query.Descending = true; break;
            default: problem ??= "order must be asc or desc."; break;
        }
        switch (group ?? "none")
        {
            case "none": query.Group = BookGrouping.None; break;
            case "series": query.Group = BookGrouping.Series; break;
            case "author": query.Group = BookGrouping.Author; break;
            case "genre": query.Group = BookGrouping.Genre; break;
            default: problem ??= "group must be none, series, author or genre."; break;
        }
        return query;
    }

    internal static List<BookSummaryResponse> ToSummaries(List<BookSummaryData> books)
    {
        List<BookSummaryResponse> items = new List<BookSummaryResponse>();
        foreach (BookSummaryData book in books)
        {
            List<BookSeriesResponse> series = new List<BookSeriesResponse>();
            foreach (SeriesEntryData entry in book.Series)
            {
                series.Add(new BookSeriesResponse { Id = entry.Id, Name = entry.Name, Position = entry.Position });
            }
            items.Add(new BookSummaryResponse
            {
                Id = book.Id,
                Title = book.Title,
                CoverUrl = book.CoverPublicId == null ? null : CoverEndpoints.Url(book.CoverPublicId, CoverSize.Small),
                CoverWidth = book.CoverPublicId == null ? null : book.CoverWidth,
                CoverHeight = book.CoverPublicId == null ? null : book.CoverHeight,
                Authors = new List<string>(book.Authors),
                Missing = book.Missing,
                Series = series,
                GroupKey = book.GroupKey,
                Status = ProgressRepository.StatusToDbValue(book.Status),
                Progress = book.Progress,
            });
        }
        return items;
    }

    // GET /api/books/v1/{id} - the book with its editions.
    public static IResult GetBook(long id, IMetadataService metadata, CurrentSession current)
    {
        BookDetailsData book = metadata.GetBook(id, current.User);
        IResult result = book == null ? ApiProblems.NotFound() : Results.Ok(ToDetailsResponse(book));
        return result;
    }

    // PUT /api/books/v1/{id} - replaces the book's metadata; returns the book.
    public static IResult UpdateBook(long id, UpdateBookRequest request, IMetadataService metadata, CurrentSession current)
    {
        BookEdit edit = new BookEdit
        {
            Title = request.Title,
            SortTitle = request.SortTitle,
            Subtitle = request.Subtitle,
            Description = request.Description,
            Contributors = new List<ContributorEdit>(),
            Series = new List<SeriesEdit>(),
            Genres = request.Genres,
            Tags = request.Tags,
            Comic = request.Comic == null ? null : new ComicEdit
            {
                VolumeNumber = request.Comic.VolumeNumber,
                ChapterNumber = request.Comic.ChapterNumber,
                ReadingDirection = request.Comic.ReadingDirection,
            },
        };
        foreach (ContributorRequest contributor in request.Contributors ?? new List<ContributorRequest>())
        {
            edit.Contributors.Add(contributor == null ? null : new ContributorEdit { Name = contributor.Name, Role = contributor.Role });
        }
        foreach (SeriesRequest series in request.Series ?? new List<SeriesRequest>())
        {
            edit.Series.Add(series == null ? null : new SeriesEdit { Name = series.Name, Position = series.Position });
        }
        return ToResult(metadata.UpdateBook(id, current.User, edit));
    }

    // PUT /api/books/v1/{id}/editions/{editionId} - replaces the edition's metadata; returns the book.
    public static IResult UpdateEdition(long id, long editionId, UpdateEditionRequest request, IMetadataService metadata, CurrentSession current)
    {
        EditionEdit edit = new EditionEdit
        {
            Publisher = request.Publisher,
            PublishedYear = request.PublishedYear,
            Isbn = request.Isbn,
            Language = request.Language,
            PageCount = request.PageCount,
        };
        return ToResult(metadata.UpdateEdition(id, editionId, current.User, edit));
    }

    // GET /api/books/v1/{id}/identify?title=&author=&isbn= - Identify's search.
    public static async Task<IResult> SearchCandidates([AsParameters] IdentifySearchRequest request, IIdentifyService identify,
        CurrentSession current, CancellationToken token)
    {
        IdentifyResult outcome = await identify.Search(request.Id, current.User, request.Title, request.Author, request.Isbn, token);
        IResult result;
        if (outcome.Status == IdentifyStatus.Success)
        {
            List<IdentifyCandidateResponse> candidates = new List<IdentifyCandidateResponse>();
            foreach (MetadataCandidate candidate in outcome.Candidates)
            {
                candidates.Add(new IdentifyCandidateResponse
                {
                    Source = "openlibrary",
                    EditionKey = candidate.EditionKey,
                    Title = candidate.Title,
                    Subtitle = candidate.Subtitle,
                    Authors = new List<string>(candidate.Authors),
                    PublishedYear = candidate.PublishedYear,
                    Publisher = candidate.Publisher,
                    Isbn = candidate.Isbn,
                    CoverPreviewUrl = candidate.CoverPreviewUrl,
                });
            }
            result = Results.Ok(new IdentifyCandidatesResponse { Candidates = candidates });
        }
        else
        {
            result = ToProblem(outcome);
        }
        return result;
    }

    // POST /api/books/v1/{id}/identify - applies a candidate; returns the book.
    public static async Task<IResult> Identify(long id, IdentifyRequest request, IIdentifyService identify, CurrentSession current,
        CancellationToken token)
    {
        IdentifyResult outcome = await identify.Identify(id, request.EditionId, current.User, request.EditionKey, request.ReplaceCover, token);
        return outcome.Status == IdentifyStatus.Success ? Results.Ok(ToDetailsResponse(outcome.Book)) : ToProblem(outcome);
    }

    // POST /api/books/v1/{id}/refresh - re-fetches the edition's matched record; returns the book.
    public static async Task<IResult> Refresh(long id, RefreshRequest request, IIdentifyService identify, CurrentSession current,
        CancellationToken token)
    {
        IdentifyResult outcome = await identify.Refresh(id, request.EditionId, current.User, request.ReplaceCover, token);
        return outcome.Status == IdentifyStatus.Success ? Results.Ok(ToDetailsResponse(outcome.Book)) : ToProblem(outcome);
    }

    private static IResult ToProblem(IdentifyResult outcome)
    {
        IResult result;
        switch (outcome.Status)
        {
            case IdentifyStatus.NotFound:
                result = ApiProblems.NotFound();
                break;
            case IdentifyStatus.InvalidSearch:
                result = Invalid("invalid-search", "Search by a valid ISBN, or by a title (and optionally an author).");
                break;
            case IdentifyStatus.InvalidKey:
                result = Invalid("invalid-edition-key", "That isn't an Open Library edition key, like /books/OL3418158M.");
                break;
            case IdentifyStatus.EditionRequired:
                result = Invalid("edition-required", "This book has more than one edition; say which one.");
                break;
            case IdentifyStatus.NothingToRefresh:
                result = ApiProblems.Create(StatusCodes.Status409Conflict, "nothing-to-refresh",
                    "This edition has no ISBN and hasn't been identified, so there's nothing to refresh from. Use Identify.");
                break;
            case IdentifyStatus.NotAtSource:
                result = ApiProblems.Create(StatusCodes.Status409Conflict, "not-at-source", "Open Library has no such record.");
                break;
            case IdentifyStatus.SourceUnavailable:
                result = ApiProblems.Create(StatusCodes.Status502BadGateway, "source-unavailable",
                    "Open Library couldn't be reached. Nothing was changed; try again later.");
                break;
            default:
                result = ToResult(new MetadataResult { Status = outcome.MetadataStatus });
                break;
        }
        return result;
    }

    private static IResult ToResult(MetadataResult outcome)
    {
        IResult result;
        switch (outcome.Status)
        {
            case MetadataStatus.Success:
                result = Results.Ok(ToDetailsResponse(outcome.Book));
                break;
            case MetadataStatus.NotFound:
                result = ApiProblems.NotFound();
                break;
            case MetadataStatus.InvalidTitle:
                result = Invalid("invalid-title", $"A title needs 1 to {MetadataService.MaxTitle} characters.");
                break;
            case MetadataStatus.TextTooLong:
                result = Invalid("text-too-long", $"Subtitles, sort titles and publishers are limited to {MetadataService.MaxTitle} characters, "
                    + $"languages to {MetadataService.MaxLanguage}, descriptions to {MetadataService.MaxDescription:N0}.");
                break;
            case MetadataStatus.InvalidName:
                result = Invalid("invalid-name", $"Names of people, series, genres and tags need 1 to {MetadataService.MaxName} characters.");
                break;
            case MetadataStatus.InvalidRole:
                result = Invalid("invalid-role", "A role is a three-letter code such as aut (author), ill (illustrator) or trl (translator).");
                break;
            case MetadataStatus.InvalidPosition:
                result = Invalid("invalid-position", "A series position is 0 or more, like 1 or 2.5.");
                break;
            case MetadataStatus.InvalidYear:
                result = Invalid("invalid-year", "The year must be between 1000 and 2999.");
                break;
            case MetadataStatus.InvalidNumber:
                result = Invalid("invalid-number", $"A volume or chapter number is 0 to {MetadataService.MaxComicNumber:N0}, like 3 or 10.5.");
                break;
            case MetadataStatus.InvalidDirection:
                result = Invalid("invalid-direction", "The reading direction must be ltr, rtl, vertical or none.");
                break;
            case MetadataStatus.InvalidPageCount:
                result = Invalid("invalid-page-count", $"The page count must be between 1 and {MetadataService.MaxPageCount:N0}.");
                break;
            default:
                result = Invalid("invalid-isbn", "That isn't a valid ISBN-10 or ISBN-13.");
                break;
        }
        return result;
    }

    private static IResult Invalid(string code, string detail)
    {
        return ApiProblems.Create(StatusCodes.Status400BadRequest, code, detail);
    }

    internal static BookDetailsResponse ToDetailsResponse(BookDetailsData book)
    {
        BookDetailsResponse response = new BookDetailsResponse
        {
            Id = book.Id,
            LibraryId = book.LibraryId,
            Title = book.Title,
            SortTitle = book.SortTitle,
            Subtitle = book.Subtitle,
            Description = book.Description,
            Contributors = new List<ContributorResponse>(),
            Series = new List<BookSeriesResponse>(),
            Genres = new List<string>(book.Genres),
            Tags = new List<string>(book.Tags),
            Editions = new List<EditionResponse>(),
            UpdatedAt = book.UpdatedAt,
            Comic = ComicMapping.ToPlace(book.Comic),
        };
        foreach (ContributorData contributor in book.Contributors)
        {
            response.Contributors.Add(new ContributorResponse { Id = contributor.Id, Name = contributor.Name, SortName = contributor.SortName, Role = contributor.Role });
        }
        foreach (SeriesEntryData entry in book.Series)
        {
            response.Series.Add(new BookSeriesResponse { Id = entry.Id, Name = entry.Name, Position = entry.Position });
        }
        foreach (EditionDetailsData details in book.Editions)
        {
            EditionData edition = details.Edition;
            EditionResponse item = new EditionResponse
            {
                Id = edition.Id,
                Name = edition.Name,
                Publisher = edition.Publisher,
                PublishedYear = edition.PublishedYear,
                Isbn = edition.Isbn,
                Language = edition.Language,
                PageCount = edition.PageCount,
                CoverUrl = details.CoverPublicId == null ? null : CoverEndpoints.Url(details.CoverPublicId, CoverSize.Medium),
                CoverWidth = details.CoverPublicId == null ? null : details.CoverWidth,
                CoverHeight = details.CoverPublicId == null ? null : details.CoverHeight,
                LookupState = LookupStateName(edition.LookupState),
                OpenLibraryKey = edition.OpenLibraryKey,
                Files = new List<EditionFileResponse>(),
            };
            foreach (EditionFileSummaryData file in details.Files)
            {
                item.Files.Add(new EditionFileResponse
                {
                    Id = file.Id,
                    Format = file.Format.ToString().ToLowerInvariant(),
                    SizeBytes = file.SizeBytes,
                    ComicPages = FileClassifier.ReadsAsPages(file.Format, file.LibraryType),
                    Missing = file.Missing,
                });
            }
            response.Editions.Add(item);
        }
        return response;
    }

    private static string LookupStateName(LookupState state)
    {
        return state switch
        {
            LookupState.Pending => "pending",
            LookupState.Matched => "matched",
            LookupState.NotFound => "not-found",
            LookupState.Failed => "failed",
            _ => "no-isbn",
        };
    }
}

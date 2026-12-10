using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Net.Http.Headers;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.Opds;

// The OPDS 1.2 catalog, signed in
// with an e-reader's device password (HTTP Basic). It mirrors the app's browsing, per user:
//   /opds                              Search, Continue Reading, the libraries
//   /opds/libraries/{id}               Recently Added, All Books (All Series for comics),
//                                      Authors, Series (books), Genres
//   /opds/libraries/{id}/recent|books|series|authors|genres, .../genre?name=
//   /opds/authors/{id}?library=        their books (in that library)
//   /opds/series/{id}                  a books series in order; a comic series' books in
//                                      reading order (its series editions first, with more than one)
//   /opds/series/{id}/editions/{seriesEditionId}
//   /opds/continue, /opds/search?q=, /opds/search.xml (OpenSearch)
//   /opds/books/{id}/files/{fileId}    a file to download
//   /opds/books/{id}/files/{fileId}/pages/{n}?width=   a CBZ page, for page streaming
// Feeds are slices of PageSize with next / previous links. KOReader (its User-Agent) never
// sees AZW3, which it can't open: those links are left out, and books with nothing else too.
// Every URL answers HEAD as well (KOReader sends HEAD /opds when a catalog is added).
public static class OpdsEndpoints
{
    public const string Root = "/opds";
    public const string SearchDescription = "/opds/search.xml";
    public const string SearchTemplate = "/opds/search?q={searchTerms}";
    public const int PageSize = 50;
    private const int ContinueLimit = 100;
    private static readonly string[] GetAndHead = { HttpMethods.Get, HttpMethods.Head };

    public static void MapOpdsEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup(Root).RequireDevicePassword(DeviceCredentials.Basic);
        group.MapMethods("", GetAndHead, Start);
        group.MapMethods("/search.xml", GetAndHead, OpenSearch);
        group.MapMethods("/search", GetAndHead, Search);
        group.MapMethods("/continue", GetAndHead, ContinueReading);
        group.MapMethods("/libraries/{id:long}", GetAndHead, Library);
        group.MapMethods("/libraries/{id:long}/recent", GetAndHead, Recent);
        group.MapMethods("/libraries/{id:long}/books", GetAndHead, AllBooks);
        group.MapMethods("/libraries/{id:long}/authors", GetAndHead, Authors);
        group.MapMethods("/libraries/{id:long}/series", GetAndHead, AllSeries);
        group.MapMethods("/libraries/{id:long}/genres", GetAndHead, Genres);
        group.MapMethods("/libraries/{id:long}/genre", GetAndHead, Genre);
        group.MapMethods("/authors/{id:long}", GetAndHead, Author);
        group.MapMethods("/series/{id:long}", GetAndHead, Series);
        group.MapMethods("/series/{id:long}/editions/{seriesEditionId:long}", GetAndHead, SeriesEdition);
        group.MapMethods("/books/{id:long}/files/{fileId:long}", GetAndHead, Download);
        group.MapMethods("/books/{id:long}/files/{fileId:long}/pages/{pageNumber:int}", GetAndHead, StreamPage);
    }

    public static string FileHref(long bookId, long fileId)
    {
        return $"{Root}/books/{bookId}/files/{fileId}";
    }

    // The page-streaming link's template; the reader fills in the page (from 0) and its
    // screen width.
    public static string PageTemplate(long bookId, long fileId)
    {
        return $"{FileHref(bookId, fileId)}/pages/{{pageNumber}}?width={{maxWidth}}";
    }

    // GET /opds
    public static IResult Start(ILibraryService libraries, IBookService books, CurrentDevice current, TimeProvider time)
    {
        OpdsFeed feed = new OpdsFeed(Root, "Armaria", false, time.GetUtcNow());
        feed.Navigation("Continue Reading", $"{Root}/continue", "Books you’re reading", true);
        Dictionary<long, int> counts = books.GetLibraryStats(current.User).ToDictionary(s => s.LibraryId, s => s.BookCount);
        foreach (LibraryData library in libraries.ListLibraries(current.User))
        {
            int count = counts.GetValueOrDefault(library.Id);
            feed.Navigation(library.Name, $"{Root}/libraries/{library.Id}", Count(count, library.Type == LibraryType.Comics ? "comic" : "book"), false);
        }
        return feed.ToResult();
    }

    // GET /opds/search.xml - the OpenSearch description apps fill in.
    public static IResult OpenSearch()
    {
        string xml = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<OpenSearchDescription xmlns=""http://a9.com/-/spec/opensearch/1.1/"">
  <ShortName>Armaria</ShortName>
  <Description>Search books, authors and series</Description>
  <InputEncoding>UTF-8</InputEncoding>
  <OutputEncoding>UTF-8</OutputEncoding>
  <Url type=""{OpdsFeed.AcquisitionType}"" template=""{SearchTemplate}""/>
</OpenSearchDescription>";
        return Results.Text(xml, OpdsFeed.OpenSearchType + ";charset=utf-8", Encoding.UTF8);
    }

    // GET /opds/search?q= - matching books, then matching authors and series.
#nullable enable
    public static IResult Search(string? q, int? page, ISearchService search, IBookService books, CurrentDevice current,
        HttpContext context, TimeProvider time)
    {
        int number = PageNumber(page);
        string self = $"{Root}/search?q={Uri.EscapeDataString(q ?? "")}";
        OpdsFeed feed = new OpdsFeed(self, $"Search: {q}", true, time.GetUtcNow());
        SearchPageData found = search.Search(new SearchQuery { Text = q ?? "", Offset = (number - 1) * PageSize, Limit = PageSize }, current.User);
        List<BookSummaryData> hits = found.Hits.Where(h => h.Kind == SearchHitKind.Book && h.Book != null).Select(h => h.Book).ToList();
        Dictionary<long, BookEntryData> entries = books.ListEntries(hits.ConvertAll(b => b.Id), current.User);
        bool koreader = IsKoReader(context);
        foreach (SearchHitData hit in found.Hits)
        {
            if (hit.Kind == SearchHitKind.Book && hit.Book != null)
            {
                AddBook(feed, hit.Book, entries, koreader);
            }
            else if (hit.Kind == SearchHitKind.Author)
            {
                feed.Navigation(hit.Name, $"{Root}/authors/{hit.Id}", $"Author · {Count(hit.BookCount, "book")}", true);
            }
            else if (hit.Kind == SearchHitKind.Series)
            {
                feed.Navigation(hit.Name, $"{Root}/series/{hit.Id}", $"Series · {Count(hit.BookCount, "book")}", true);
            }
        }
        feed.Pages(self, number, number * PageSize < found.Total);
        return feed.ToResult();
    }
#nullable disable

    // GET /opds/continue - in progress, most recently read first, every library.
    public static IResult ContinueReading(IBookService books, CurrentDevice current, HttpContext context, TimeProvider time)
    {
        OpdsFeed feed = new OpdsFeed($"{Root}/continue", "Continue Reading", true, time.GetUtcNow());
        AddBooks(feed, books, books.ContinueReading(current.User, ContinueLimit), current, context);
        return feed.ToResult();
    }

    // GET /opds/libraries/{id}
    public static IResult Library(long id, ILibraryService libraries, CurrentDevice current, TimeProvider time)
    {
        LibraryData library = libraries.ListLibraries(current.User).Find(l => l.Id == id);
        if (library == null)
        {
            return NotFound();
        }
        string at = $"{Root}/libraries/{id}";
        OpdsFeed feed = new OpdsFeed(at, library.Name, false, time.GetUtcNow());
        feed.Navigation("Recently Added", $"{at}/recent", null, true);
        if (library.Type == LibraryType.Comics)
        {
            feed.Navigation("All Series", $"{at}/series", null, false);
            feed.Navigation("Authors", $"{at}/authors", null, false);
        }
        else
        {
            feed.Navigation("All Books", $"{at}/books", null, true);
            feed.Navigation("Authors", $"{at}/authors", null, false);
            feed.Navigation("Series", $"{at}/series", null, false);
        }
        feed.Navigation("Genres", $"{at}/genres", null, false);
        return feed.ToResult();
    }

    // GET /opds/libraries/{id}/recent - newest first.
    public static IResult Recent(long id, int? page, IBookService books, CurrentDevice current, HttpContext context, TimeProvider time)
    {
        BookQuery query = new BookQuery { LibraryId = id, Sort = BookSort.Added, Descending = true };
        return BookFeed($"{Root}/libraries/{id}/recent", "Recently Added", query, page, books, current, context, time);
    }

    // GET /opds/libraries/{id}/books - by title.
    public static IResult AllBooks(long id, int? page, IBookService books, CurrentDevice current, HttpContext context, TimeProvider time)
    {
        BookQuery query = new BookQuery { LibraryId = id, Sort = BookSort.Title };
        return BookFeed($"{Root}/libraries/{id}/books", "All Books", query, page, books, current, context, time);
    }

    // GET /opds/libraries/{id}/authors - each with their book count here.
    public static IResult Authors(long id, int? page, IBookService books, CurrentDevice current, TimeProvider time)
    {
        return GroupFeed(id, BookGrouping.Author, "Authors", page, books, current, time,
            group => ($"{Root}/authors/{group.Id}?library={id}", true));
    }

    // GET /opds/libraries/{id}/genres
    public static IResult Genres(long id, int? page, IBookService books, CurrentDevice current, TimeProvider time)
    {
        return GroupFeed(id, BookGrouping.Genre, "Genres", page, books, current, time,
            group => ($"{Root}/libraries/{id}/genre?name={Uri.EscapeDataString(group.Name)}", true));
    }

    // GET /opds/libraries/{id}/series - a books library's series (with counts), or a Comics
    // library's series by name ("38 volumes").
    public static IResult AllSeries(long id, int? page, ILibraryService libraries, IBookService books, IComicService comics,
        CurrentDevice current, TimeProvider time)
    {
        LibraryData library = libraries.ListLibraries(current.User).Find(l => l.Id == id);
        if (library == null)
        {
            return NotFound();
        }
        if (library.Type != LibraryType.Comics)
        {
            return GroupFeed(id, BookGrouping.Series, "Series", page, books, current, time, group => ($"{Root}/series/{group.Id}", true));
        }

        int number = PageNumber(page);
        string self = $"{Root}/libraries/{id}/series";
        ComicSeriesPageData found = comics.ListSeries(new ComicSeriesQuery
        {
            UserId = current.User.Id,
            LibraryId = id,
            Sort = ComicSeriesSort.Name,
            Offset = (number - 1) * PageSize,
            Limit = PageSize + 1,
        }, current.User);
        OpdsFeed feed = new OpdsFeed(self, "All Series", false, time.GetUtcNow());
        foreach (ComicSeriesTileData tile in found.Series.Take(PageSize))
        {
            feed.Navigation(tile.Name, $"{Root}/series/{tile.Id}", Count(tile.BookCount, tile.Unit), true);
        }
        feed.Pages(self, number, found.Series.Count > PageSize);
        return feed.ToResult();
    }

    // GET /opds/libraries/{id}/genre?name= - by title.
#nullable enable
    public static IResult Genre(long id, string? name, int? page, IBookService books, CurrentDevice current, HttpContext context, TimeProvider time)
    {
        BookQuery query = new BookQuery { LibraryId = id, Genre = name ?? "", Sort = BookSort.Title };
        return BookFeed($"{Root}/libraries/{id}/genre?name={Uri.EscapeDataString(name ?? "")}", name ?? "Genre", query, page, books, current, context, time);
    }
#nullable disable

    // GET /opds/authors/{id}?library= - by title, in that library (or every library).
    public static IResult Author(long id, long? library, int? page, IBookService books, CurrentDevice current, HttpContext context,
        TimeProvider time)
    {
        PersonSummaryData author = books.GetAuthor(id, current.User);
        if (author == null)
        {
            return NotFound();
        }
        string self = library == null ? $"{Root}/authors/{id}" : $"{Root}/authors/{id}?library={library}";
        BookQuery query = new BookQuery { AuthorId = id, LibraryId = library, Sort = BookSort.Title };
        return BookFeed(self, author.Name, query, page, books, current, context, time);
    }

    // GET /opds/series/{id} - a books series in series order; a comic series' books in
    // reading order, or its series editions when it has more than one.
    public static IResult Series(long id, int? page, IBookService books, IComicService comics, CurrentDevice current,
        HttpContext context, TimeProvider time)
    {
        ComicSeriesDetailsData comic = comics.GetSeries(id, current.User);
        if (comic != null)
        {
            string self = $"{Root}/series/{id}";
            if (comic.Editions.Count == 1)
            {
                return ComicFeed(self, comic.Name, comic.Name, comic.Editions[0], page, books, current, context, time);
            }
            OpdsFeed editions = new OpdsFeed(self, comic.Name, false, time.GetUtcNow());
            foreach (ComicSeriesEditionData edition in comic.Editions)
            {
                editions.Navigation(edition.Name, $"{self}/editions/{edition.Id}", Count(edition.Books.Count, "book"), true);
            }
            return editions.ToResult();
        }

        SeriesSummaryData series = books.GetSeries(id, current.User);
        if (series == null)
        {
            return NotFound();
        }
        BookQuery query = new BookQuery { SeriesId = id, Sort = BookSort.Series };
        return BookFeed($"{Root}/series/{id}", series.Name, query, page, books, current, context, time);
    }

    // GET /opds/series/{id}/editions/{seriesEditionId}
    public static IResult SeriesEdition(long id, long seriesEditionId, int? page, IBookService books, IComicService comics,
        CurrentDevice current, HttpContext context, TimeProvider time)
    {
        ComicSeriesDetailsData comic = comics.GetSeries(id, current.User);
        ComicSeriesEditionData edition = comic?.Editions.Find(e => e.Id == seriesEditionId);
        return edition == null
            ? NotFound()
            : ComicFeed($"{Root}/series/{id}/editions/{seriesEditionId}", $"{comic.Name} ({edition.Name})", comic.Name, edition, page, books,
                current, context, time);
    }

    // GET /opds/books/{id}/files/{fileId} - the file itself, as the app's download sends it
    // (named as on disk, ranges for resuming, the hash as the ETag).
    public static IResult Download(long id, long fileId, IBookService books, CurrentDevice current, HttpContext context)
    {
        DownloadData file = books.GetDownload(id, fileId, current.User);
        IResult result = NotFound();
        if (file != null)
        {
            context.Response.Headers.CacheControl = "private, no-cache";
            result = Results.File(file.FullPath, file.ContentType, file.FileName,
                entityTag: new EntityTagHeaderValue($"\"{file.Sha256}\""), enableRangeProcessing: true);
        }
        return result;
    }

    // GET /opds/books/{id}/files/{fileId}/pages/{pageNumber}?width= - one CBZ page for page
    // streaming (OPDS-PSE): as JPEG at the width asked for, snapped up to a step, or the
    // original when that isn't narrower (re-encoded as JPEG unless it's JPEG, PNG or GIF).
    // Revalidated by ETag like the app's pages. KOReader asks for exactly the page it shows,
    // when it shows it, so its GETs are its reading: each records the place, and the last
    // page marks the book finished. Other apps may
    // fetch ahead, so theirs record nothing, and neither does HEAD.
#nullable enable
    public static IResult StreamPage(long id, long fileId, int pageNumber, string? width, IComicPageService comics, IProgressService progress,
        CurrentDevice current, HttpContext context)
    {
        // A reader that left {maxWidth} as it is gets the original.
        int? wanted = int.TryParse(width, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value > 0 ? value : null;
        ComicPageSource? page = comics.FindPage(id, fileId, pageNumber, wanted, current.User, jpeg: true);
        if (page == null)
        {
            return NotFound();
        }

        IResult result;
        EntityTagHeaderValue tag = new EntityTagHeaderValue(page.ETag);
        context.Response.Headers.CacheControl = "private, no-cache";
        if (BookEndpoints.Matches(context.Request.GetTypedHeaders().IfNoneMatch, tag))
        {
            context.Response.Headers.ETag = page.ETag;
            result = Results.StatusCode(StatusCodes.Status304NotModified);
        }
        else
        {
            ComicPageImage? image = comics.ReadPage(page);
            if (image == null)
            {
                return NotFound();
            }
            result = Results.Bytes(image.Data, image.ContentType, entityTag: tag);
        }
        if (HttpMethods.IsGet(context.Request.Method) && IsKoReader(context))
        {
            RecordReading(id, fileId, page, progress, current);
        }
        return result;
    }
#nullable disable

    // Saved before the page goes out: KOReader asks for the next one only after this one
    // arrives, so its places land in order.
    private static void RecordReading(long bookId, long fileId, ComicPageSource page, IProgressService progress, CurrentDevice current)
    {
        ProgressResult saved = progress.SavePosition(bookId, page.EditionId, current.User, current.Device, new PositionEdit
        {
            FileId = fileId,
            ResourceIndex = page.Index,
            Progression = 0,
            AnchorKind = AnchorKind.None,
        });
        if (saved.Status == ProgressStatus.Success && page.Index == page.PageCount - 1)
        {
            progress.SetStatus(bookId, current.User, ReadingStatus.Finished);
        }
    }

    // A slice of a book listing as an acquisition feed.
    private static IResult BookFeed(string self, string title, BookQuery query, int? page, IBookService books, CurrentDevice current,
        HttpContext context, TimeProvider time)
    {
        int number = PageNumber(page);
        query.UserId = current.User.Id;
        query.Offset = (number - 1) * PageSize;
        query.Limit = PageSize + 1;
        BookPageData found = books.ListBooks(query, current.User);
        if (found == null)
        {
            return NotFound();
        }
        OpdsFeed feed = new OpdsFeed(self, title, true, time.GetUtcNow());
        AddBooks(feed, books, found.Books.Take(PageSize).ToList(), current, context);
        feed.Pages(self, number, found.Books.Count > PageSize);
        return feed.ToResult();
    }

    // A library's authors, series or genres with their counts, a slice at a time.
    private static IResult GroupFeed(long libraryId, BookGrouping grouping, string title, int? page, IBookService books,
        CurrentDevice current, TimeProvider time, Func<BookGroupData, (string Href, bool Acquisition)> link)
    {
        BookGroupsData groups = books.ListGroups(new BookQuery { UserId = current.User.Id, LibraryId = libraryId, Group = grouping }, current.User);
        if (groups == null)
        {
            return NotFound();
        }
        int number = PageNumber(page);
        string self = $"{Root}/libraries/{libraryId}/{(grouping == BookGrouping.Author ? "authors" : grouping == BookGrouping.Genre ? "genres" : "series")}";
        // The last group holds the books with none (no author, series or genre).
        List<BookGroupData> named = groups.Groups.Where(g => g.Key != "none" && g.Name != null).ToList();
        OpdsFeed feed = new OpdsFeed(self, title, false, time.GetUtcNow());
        foreach (BookGroupData group in named.Skip((number - 1) * PageSize).Take(PageSize))
        {
            (string href, bool acquisition) = link(group);
            feed.Navigation(group.Name, href, Count(group.Count, "book"), acquisition);
        }
        feed.Pages(self, number, named.Count > number * PageSize);
        return feed.ToResult();
    }

    // A comic series edition's books in reading order, titled as the app labels them
    // ("Vol. 3 · The Golden Age").
    private static IResult ComicFeed(string self, string title, string seriesName, ComicSeriesEditionData edition, int? page, IBookService books,
        CurrentDevice current, HttpContext context, TimeProvider time)
    {
        int number = PageNumber(page);
        List<ComicBookData> slice = edition.Books.Skip((number - 1) * PageSize).Take(PageSize).ToList();
        Dictionary<long, BookEntryData> entries = books.ListEntries(slice.ConvertAll(b => b.Book.Id), current.User);
        bool koreader = IsKoReader(context);
        OpdsFeed feed = new OpdsFeed(self, title, true, time.GetUtcNow());
        foreach (ComicBookData book in slice)
        {
            AddBook(feed, book.Book, entries, koreader, ComicTitle(book, seriesName));
        }
        feed.Pages(self, number, edition.Books.Count > number * PageSize);
        return feed.ToResult();
    }

    private static void AddBooks(OpdsFeed feed, IBookService books, List<BookSummaryData> list, CurrentDevice current, HttpContext context)
    {
        Dictionary<long, BookEntryData> entries = books.ListEntries(list.ConvertAll(b => b.Id), current.User);
        bool koreader = IsKoReader(context);
        foreach (BookSummaryData book in list)
        {
            AddBook(feed, book, entries, koreader);
        }
    }

    // A book with the files this reader can open; one with none is left out.
    private static void AddBook(OpdsFeed feed, BookSummaryData book, Dictionary<long, BookEntryData> entries, bool koreader, string title = null)
    {
        BookEntryData entry = entries.GetValueOrDefault(book.Id);
        List<EntryFileData> files = entry == null ? new List<EntryFileData>() : FilesFor(entry, koreader);
        if (files.Count > 0)
        {
            feed.Book(book, entry, files, title);
        }
    }

    // KOReader can't open AZW3, so its feeds leave those files out.
    public static List<EntryFileData> FilesFor(BookEntryData entry, bool koreader)
    {
        return koreader ? entry.Files.FindAll(f => f.Format != FileFormat.Azw3) : entry.Files;
    }

    // KOReader's OPDS requests send "KOReader/<version> (<device>; ...)" (seen from a Kobo).
    public static bool IsKoReader(HttpContext context)
    {
        return context.Request.Headers.UserAgent.ToString().StartsWith("KOReader/", StringComparison.Ordinal);
    }

    // "Vol. 3 · The Golden Age", "#12 · …", "Ch. 40.5 · …". A title that starts with the
    // series name came from the file name, which already says the number ("Berserk v03"),
    // and a special has none: those keep their title alone.
    public static string ComicTitle(ComicBookData book, string seriesName)
    {
        if (book.Book.Title.StartsWith(seriesName, StringComparison.OrdinalIgnoreCase))
        {
            return book.Book.Title;
        }
        List<string> parts = new List<string>();
        if (book.VolumeNumber != null)
        {
            string n = book.VolumeNumber.Value.ToString("0.##", CultureInfo.InvariantCulture);
            parts.Add(book.VolumeKind == VolumeKind.Issue ? $"#{n}" : $"Vol. {n}");
        }
        if (book.ChapterNumber != null)
        {
            parts.Add($"Ch. {book.ChapterNumber.Value.ToString("0.##", CultureInfo.InvariantCulture)}");
        }
        string label = string.Join(", ", parts);
        return label.Length == 0 ? book.Book.Title : $"{label} · {book.Book.Title}";
    }

    // "1 book", "14 books", "38 volumes".
    private static string Count(int count, string unit)
    {
        return $"{count.ToString("N0", CultureInfo.InvariantCulture)} {unit}{(count == 1 ? "" : "s")}";
    }

    private static int PageNumber(int? page)
    {
        return page == null || page < 1 ? 1 : page.Value;
    }

    private static IResult NotFound()
    {
        return Results.NotFound();
    }
}

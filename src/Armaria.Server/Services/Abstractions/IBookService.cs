using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// Browsing: everything here is limited to what the user can see.
public interface IBookService
{
    // One slice of a listing (see IBookRepository.ListPage). Null when the query names a
    // library that doesn't exist.
    BookPageData ListBooks(BookQuery query, UserData user);

    // The groups of a grouped listing. Null when the query names a library that doesn't exist.
    BookGroupsData ListGroups(BookQuery query, UserData user);

    // These books, in the order given; ones the user can't see (or whose files are all
    // missing) are left out. For pages refreshing cards a live-updates hint named.
    List<BookSummaryData> ListByIds(List<long> ids, UserData user);

    // Catalog entries' descriptions and downloadable files (OPDS), by book id.
    Dictionary<long, BookEntryData> ListEntries(List<long> ids, UserData user);

    // Home's Discover row: random books the user hasn't started or finished.
    List<BookSummaryData> Discover(UserData user, int limit);
    // Home's reading rows: in progress (latest first), the next unread book of series with
    // a finished one, finished (longest ago first).
    List<BookSummaryData> ContinueReading(UserData user, int limit);
    List<BookSummaryData> NextInSeries(UserData user, int limit);
    List<BookSummaryData> ReadAgain(UserData user, int limit);

    // Null when there's no such author with a book the user can see.
    PersonSummaryData GetAuthor(long id, UserData user);

    // Null when there's no such series with a book the user can see.
    SeriesSummaryData GetSeries(long id, UserData user);

    // Each library's book count and collage covers, for this user.
    List<LibraryStatsData> GetLibraryStats(UserData user);

    // A library's genres and tags with counts, for its filters. Null when the library
    // doesn't exist.
    LibraryFacetsData GetFacets(long libraryId, UserData user);

    // A file to send, or null when the user can't see it, it's missing, or its path would
    // leave the library folder.
    DownloadData GetDownload(long bookId, long fileId, UserData user);

    // Where these files stand for a device checking its downloads: the ones the user can
    // still see, with their current hash and whether they're missing. Left out = gone.
    List<FileStateData> ListFileStates(List<long> fileIds, UserData user);
}

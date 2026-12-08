using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess.Abstractions;

// Every read is filtered to what the query's user can see (a shared edition, or one
// private to them); books whose visible files are all missing are left out unless asked
// for.
public interface IBookRepository
{
    // One slice of a listing, with the total row count. Grouped, rows are (group, book)
    // pairs in group order, then the sort; a book in two groups appears in each. An
    // unknown SeriesId gives an empty page.
    BookPageData ListPage(BookQuery query);

    // The groups of a grouped listing, in the same order as ListPage's rows, with counts.
    BookGroupsData ListGroups(BookQuery query);

    // These books' summaries (title, cover, authors, series) in the order given; ids the
    // user can't see are left out.
    List<BookSummaryData> ListSummaries(List<long> ids, long userId);

    // These books' descriptions and downloadable files (visible editions, files on disk),
    // by book id; a book the user can't see has no files.
    Dictionary<long, BookEntryData> ListEntries(List<long> ids, long userId);

    // Which of these books the user can see, missing ones included (live-updates hints).
    HashSet<long> GetVisibleIds(IReadOnlyCollection<long> ids, long userId);

    // Up to limit random books (with a file that's there) the user hasn't started or finished.
    List<BookSummaryData> ListRandomUnread(long userId, int limit);
    // Home's reading rows (BookRepository says what each picks).
    List<BookSummaryData> ListContinueReading(long userId, int limit);
    List<BookSummaryData> ListNextInSeries(long userId, int limit);
    List<BookSummaryData> ListReadAgain(long userId, int limit);

    // Null when no such person, or none of their books are visible.
    PersonSummaryData GetAuthor(long personId, long userId);

    // Counted over same-named series in every library. Null when no such series, or none
    // of its books are visible.
    SeriesSummaryData GetSeries(long seriesId, long userId);

    // Every library's visible book count and up to coversPerLibrary recent covers.
    List<LibraryStatsData> GetLibraryStats(long userId, int coversPerLibrary);

    // The genres and tags of the library's visible books (with a file that's there), by name.
    LibraryFacetsData GetFacets(long libraryId, long userId);

    // A file of a visible edition of this book that's still on disk; null otherwise.
    DownloadFileData GetDownload(long bookId, long fileId, long userId);

    // The files of these ids the user can still see (any order; missing files included).
    List<FileStateData> ListFileStates(List<long> fileIds, long userId);

    // The same file, with what the comic reader needs (its reading direction); null otherwise.
    ComicFileData GetComicFile(long bookId, long fileId, long userId);

    // A stored file's pages in order (empty for files without page rows).
    List<ComicPageData> ListComicPages(long storedFileId);

    // One page; null when there's no page at that index.
    ComicPageData GetComicPage(long storedFileId, int index);
}

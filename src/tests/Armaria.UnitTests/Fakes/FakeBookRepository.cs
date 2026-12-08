using System.Collections.Generic;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.UnitTests.Fakes;

public sealed class FakeBookRepository : IBookRepository
{
    public DownloadFileData Download { get; set; }
    public ComicFileData ComicFile { get; set; }
    public List<ComicPageData> ComicPages { get; } = new List<ComicPageData>();
    public BookQuery LastQuery { get; private set; }

    public BookPageData ListPage(BookQuery query)
    {
        LastQuery = query;
        return new BookPageData();
    }

    public BookGroupsData ListGroups(BookQuery query)
    {
        LastQuery = query;
        return new BookGroupsData();
    }

    // ListSummaries answers with a summary titled "Book <id>" for every id asked for.
    public List<long> SummaryIds { get; private set; }

    public Dictionary<long, BookEntryData> ListEntries(List<long> ids, long userId)
    {
        return new Dictionary<long, BookEntryData>();
    }

    public List<BookSummaryData> ListSummaries(List<long> ids, long userId)
    {
        SummaryIds = ids;
        return ids.ConvertAll(id => new BookSummaryData { Id = id, Title = $"Book {id}", SortTitle = $"Book {id}" });
    }

    public HashSet<long> GetVisibleIds(IReadOnlyCollection<long> ids, long userId) => new HashSet<long>(ids);

    public List<BookSummaryData> ListRandomUnread(long userId, int limit) => new List<BookSummaryData>();
    public List<BookSummaryData> ListContinueReading(long userId, int limit) => new List<BookSummaryData>();
    public List<BookSummaryData> ListNextInSeries(long userId, int limit) => new List<BookSummaryData>();
    public List<BookSummaryData> ListReadAgain(long userId, int limit) => new List<BookSummaryData>();

    public PersonSummaryData GetAuthor(long personId, long userId) => null;

    public SeriesSummaryData GetSeries(long seriesId, long userId) => null;

    public List<LibraryStatsData> GetLibraryStats(long userId, int coversPerLibrary) => new List<LibraryStatsData>();

    public LibraryFacetsData GetFacets(long libraryId, long userId) => new LibraryFacetsData();

    public DownloadFileData GetDownload(long bookId, long fileId, long userId) => Download;

    public List<FileStateData> FileStates { get; } = new List<FileStateData>();

    public List<FileStateData> ListFileStates(List<long> fileIds, long userId) => FileStates.FindAll(f => fileIds.Contains(f.FileId));

    public ComicFileData GetComicFile(long bookId, long fileId, long userId) => ComicFile;

    public List<ComicPageData> ListComicPages(long storedFileId) => new List<ComicPageData>(ComicPages);

    public ComicPageData GetComicPage(long storedFileId, int index) => ComicPages.Find(p => p.Index == index);
}

using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.UnitTests.Fakes;

public sealed class FakeBookService : IBookService
{
    // Null = no such library.
    public BookPageData Page { get; set; } = new BookPageData();
    public BookGroupsData Groups { get; set; } = new BookGroupsData();
    public List<BookSummaryData> Discovered { get; set; } = new List<BookSummaryData>();
    public PersonSummaryData Author { get; set; }
    public SeriesSummaryData Series { get; set; }
    public List<LibraryStatsData> Stats { get; set; } = new List<LibraryStatsData>();
    public DownloadData Download { get; set; }
    // Null = no such library.
    public LibraryFacetsData Facets { get; set; } = new LibraryFacetsData();

    public BookQuery LastQuery { get; private set; }
    public long? LastUserId { get; private set; }
    public int? LastLimit { get; private set; }

    public BookPageData ListBooks(BookQuery query, UserData user)
    {
        LastQuery = query;
        LastUserId = user.Id;
        return Page;
    }

    public BookGroupsData ListGroups(BookQuery query, UserData user)
    {
        LastQuery = query;
        LastUserId = user.Id;
        return Groups;
    }

    public List<long> LastIds { get; private set; }

    // Answers with a summary titled "Book <id>" for every id asked for.
    public List<BookSummaryData> ListByIds(List<long> ids, UserData user)
    {
        LastIds = ids;
        LastUserId = user.Id;
        return ids.ConvertAll(id => new BookSummaryData { Id = id, Title = $"Book {id}", SortTitle = $"Book {id}" });
    }

    public Dictionary<long, BookEntryData> ListEntries(List<long> ids, UserData user)
    {
        return new Dictionary<long, BookEntryData>();
    }

    public List<BookSummaryData> Discover(UserData user, int limit)
    {
        LastUserId = user.Id;
        LastLimit = limit;
        return Discovered;
    }

    // The Home row last asked for ("continue", "next", "again") and what it returns.
    public string LastRow { get; private set; }
    public List<BookSummaryData> RowBooks { get; set; } = new List<BookSummaryData>();

    public List<BookSummaryData> ContinueReading(UserData user, int limit) => Row("continue", user, limit);
    public List<BookSummaryData> NextInSeries(UserData user, int limit) => Row("next", user, limit);
    public List<BookSummaryData> ReadAgain(UserData user, int limit) => Row("again", user, limit);

    private List<BookSummaryData> Row(string row, UserData user, int limit)
    {
        LastRow = row;
        LastUserId = user.Id;
        LastLimit = limit;
        return RowBooks;
    }

    public PersonSummaryData GetAuthor(long id, UserData user)
    {
        LastUserId = user.Id;
        return Author;
    }

    public SeriesSummaryData GetSeries(long id, UserData user)
    {
        LastUserId = user.Id;
        return Series;
    }

    public List<LibraryStatsData> GetLibraryStats(UserData user)
    {
        LastUserId = user.Id;
        return Stats;
    }

    public LibraryFacetsData GetFacets(long libraryId, UserData user)
    {
        LastUserId = user.Id;
        return Facets;
    }

    public DownloadData GetDownload(long bookId, long fileId, UserData user)
    {
        LastUserId = user.Id;
        return Download;
    }

    public List<FileStateData> FileStates { get; } = new List<FileStateData>();

    public List<FileStateData> ListFileStates(List<long> fileIds, UserData user)
    {
        LastUserId = user.Id;
        return FileStates.FindAll(f => fileIds.Contains(f.FileId));
    }
}

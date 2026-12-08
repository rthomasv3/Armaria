using System;
using System.Collections.Generic;
using System.Linq;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

// What reading progress adds to browsing: each summary's status and percentage, the
// last-read sort, and Home's Continue Reading, Next in Series and Read Again rows. The
// reading state is written through ProgressRepository, as the app writes it.
public sealed class BookReadingRowsTests : IDisposable
{
    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly BookRepository _books;
    private readonly ProgressRepository _progress;
    private readonly long _library;
    private readonly long _me;
    private readonly long _other;

    public BookReadingRowsTests()
    {
        _books = new BookRepository(_db.ConnectionManager);
        _progress = new ProgressRepository(_db.ConnectionManager);
        _library = ImportRepositoryTests.AddLibrary(_db);
        UserRepository users = new UserRepository(_db.ConnectionManager);
        _me = users.Add(new UserData { Username = "me", PasswordHash = "h", Role = UserRole.User });
        _other = users.Add(new UserData { Username = "other", PasswordHash = "h", Role = UserRole.User });
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    [Fact]
    public void Summaries_CarryThisUsersStatusAndPercentage()
    {
        long reading = Add("Reading");
        long done = Add("Done");
        long cleared = Add("Cleared");
        long fresh = Add("Fresh");
        Read(reading, 1000, total: 0.25);
        Read(done, 1000, total: 0.5);
        _progress.SetStatus(_me, done, ReadingStatus.Finished, 2000);
        Read(cleared, 1000, total: 0.5);
        _progress.SetStatus(_me, cleared, ReadingStatus.Unread, 2000);

        Dictionary<string, BookSummaryData> mine = _books.ListSummaries(new List<long> { reading, done, cleared, fresh }, _me).ToDictionary(b => b.Title);
        BookSummaryData theirs = Assert.Single(_books.ListSummaries(new List<long> { reading }, _other));

        Assert.Equal((ReadingStatus.InProgress, (double?)0.25), (mine["Reading"].Status, mine["Reading"].Progress));
        Assert.Equal((ReadingStatus.Finished, (double?)0.5), (mine["Done"].Status, mine["Done"].Progress));
        Assert.Equal((ReadingStatus.Unread, (double?)null), (mine["Cleared"].Status, mine["Cleared"].Progress));
        Assert.Equal((ReadingStatus.Unread, (double?)null), (mine["Fresh"].Status, mine["Fresh"].Progress));
        Assert.Equal((ReadingStatus.Unread, (double?)null), (theirs.Status, theirs.Progress));
    }

    [Fact]
    public void Summaries_TakeThePercentageOfTheEditionReadLast()
    {
        long book = Add("Two Editions");
        long second = AddEdition(book);
        Read(book, 1000, total: 0.75);
        Read(book, 2000, total: 0.1, editionId: second);

        Assert.Equal(0.1, Assert.Single(_books.ListSummaries(new List<long> { book }, _me)).Progress);
    }

    [Fact]
    public void LastReadSort_NewestFirstOrOldest_NeverReadLastEitherWay()
    {
        long old = Add("Old");
        long recent = Add("Recent");
        Add("Never");
        Read(old, 1000);
        Read(recent, 2000);

        Assert.Equal(new[] { "Recent", "Old", "Never" }, Titles(new BookQuery { Sort = BookSort.LastRead, Descending = true }));
        Assert.Equal(new[] { "Old", "Recent", "Never" }, Titles(new BookQuery { Sort = BookSort.LastRead }));
        Assert.Equal(new[] { "Recent", "Old", "Never" }, Titles(new BookQuery { Sort = BookSort.LastRead, Descending = true, Group = BookGrouping.Genre }));
    }

    [Fact]
    public void Discover_IncludesBooksMarkedUnread()
    {
        long cleared = Add("Cleared");
        long reading = Add("Reading");
        Read(cleared, 1000);
        _progress.SetStatus(_me, cleared, ReadingStatus.Unread, 2000);
        Read(reading, 1000);

        Assert.Equal("Cleared", Assert.Single(_books.ListRandomUnread(_me, 10)).Title);
    }

    [Fact]
    public void ContinueReading_InProgressOnly_ReadMostRecentlyFirst()
    {
        long a = Add("A");
        long b = Add("B");
        long done = Add("Done");
        long cleared = Add("Cleared");
        Read(a, 3000);
        Read(b, 1000);
        Read(b, 4000);
        Read(done, 5000);
        _progress.SetStatus(_me, done, ReadingStatus.Finished, 5000);
        Read(cleared, 6000);
        _progress.SetStatus(_me, cleared, ReadingStatus.Unread, 7000);

        Assert.Equal(new[] { "B", "A" }, _books.ListContinueReading(_me, 10).Select(x => x.Title));
        Assert.Empty(_books.ListContinueReading(_other, 10));
        Assert.Single(_books.ListContinueReading(_me, 1));
    }

    [Fact]
    public void NextInSeries_TheBookAfterTheHighestFinished_WhenItsUnread()
    {
        // Mistborn: 1 and 2 finished, 2.5 next (decimals are part of the order).
        long m1 = Add("Mistborn 1", ("Mistborn", 1));
        long m2 = Add("Mistborn 2", ("Mistborn", 2));
        Add("Mistborn 2.5", ("Mistborn", 2.5));
        Add("Mistborn 3", ("Mistborn", 3));
        Finish(m1, 1000);
        Finish(m2, 2000);

        // Dune: started at 3, so 4 is next, never 1.
        Add("Dune 1", ("Dune", 1));
        long d3 = Add("Dune 3", ("Dune", 3));
        Add("Dune 4", ("Dune", 4));
        Finish(d3, 3000);

        // Expanse: the next book is in progress, so nothing (it's in Continue Reading).
        long e1 = Add("Expanse 1", ("Expanse", 1));
        long e2 = Add("Expanse 2", ("Expanse", 2));
        Add("Expanse 3", ("Expanse", 3));
        Finish(e1, 4000);
        Read(e2, 4500);

        // Discworld: the last book is finished; nothing after it.
        Add("Discworld 1", ("Discworld", 1));
        long w2 = Add("Discworld 2", ("Discworld", 2));
        Finish(w2, 5000);

        Assert.Equal(new[] { "Dune 4", "Mistborn 2.5" }, _books.ListNextInSeries(_me, 10).Select(x => x.Title));
        Assert.Empty(_books.ListNextInSeries(_other, 10));
    }

    [Fact]
    public void NextInSeries_MarkedUnreadCounts_UnpositionedNeverPicked_OneBookOnce()
    {
        long a1 = Add("A1", ("Alpha", 1));
        long cleared = Add("A2", ("Alpha", 2));
        Finish(a1, 1000);
        Read(cleared, 1500);
        _progress.SetStatus(_me, cleared, ReadingStatus.Unread, 1600);

        // A book with no position in the series is never the next one.
        long b1 = Add("B1", ("Beta", 1));
        Add("B extra");
        Execute($"INSERT INTO book_series (book_id, series_id, position) SELECT b.id, s.id, NULL FROM book b, series s WHERE b.title = 'B extra' AND s.name = 'Beta'");
        Finish(b1, 2000);

        // Next in two series at once: listed once.
        long c1 = Add("C1", ("Gamma", 1));
        long d1 = Add("D1", ("Delta", 1));
        Add("Shared", ("Gamma", 2), ("Delta", 2));
        Finish(c1, 3000);
        Finish(d1, 4000);

        Assert.Equal(new[] { "Shared", "A2" }, _books.ListNextInSeries(_me, 10).Select(x => x.Title));
    }

    [Fact]
    public void ReadAgain_FinishedOnly_FinishedLongestAgoFirst()
    {
        long recent = Add("Recent");
        long old = Add("Old");
        long reading = Add("Reading");
        Finish(recent, 3000);
        Finish(old, 1000);
        Read(reading, 2000);

        Assert.Equal(new[] { "Old", "Recent" }, _books.ListReadAgain(_me, 10).Select(x => x.Title));
    }

    private long Add(string title, params (string Name, double Position)[] series)
    {
        return BookBrowseTests.Add(_db, _library, title, series: series, genres: new[] { "Fantasy" });
    }

    // Another edition of the book, with its own file.
    private long AddEdition(long bookId)
    {
        Execute($@"INSERT INTO edition (book_id, name, lookup_state, created_at, updated_at)
                   SELECT book_id, 'Second', lookup_state, 1, 1 FROM edition WHERE book_id = {bookId} LIMIT 1;
                   INSERT INTO file (edition_id, stored_file_id, format, created_at)
                   SELECT last_insert_rowid(), f.stored_file_id, f.format, 1 FROM file f JOIN edition e ON e.id = f.edition_id
                   WHERE e.book_id = {bookId} LIMIT 1;");
        return long.Parse(ImportRepositoryTests.Query(_db, $"SELECT MAX(id) FROM edition WHERE book_id = {bookId}"));
    }

    private void Read(long bookId, long at, double? total = null, long? editionId = null)
    {
        long edition = editionId ?? long.Parse(ImportRepositoryTests.Query(_db, $"SELECT MIN(id) FROM edition WHERE book_id = {bookId}"));
        long file = long.Parse(ImportRepositoryTests.Query(_db, $"SELECT MIN(id) FROM file WHERE edition_id = {edition}"));
        Assert.Equal(ProgressWrite.Saved, _progress.SavePosition(_me, bookId,
            new PositionData { EditionId = edition, FileId = file, ResourceIndex = 0, AnchorKind = AnchorKind.None, ReadAt = at, TotalProgression = total }));
    }

    private void Finish(long bookId, long at)
    {
        Assert.Equal(ProgressWrite.Saved, _progress.SetStatus(_me, bookId, ReadingStatus.Finished, at));
    }

    private List<string> Titles(BookQuery query)
    {
        query.UserId = _me;
        query.Limit = 100;
        return _books.ListPage(query).Books.ConvertAll(b => b.Title);
    }

    private void Execute(string sql)
    {
        BookBrowseTests.Execute(_db, sql);
    }
}

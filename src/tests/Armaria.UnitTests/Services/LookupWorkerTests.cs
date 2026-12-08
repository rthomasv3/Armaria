using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Logging;
using Armaria.Server.Metadata.Models;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.DataAccess;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

// The worker against a real (in-memory) database, so the gap-filling SQL is tested too.
public sealed class LookupWorkerTests : IDisposable
{
    private readonly FakeLiveHints _hints = new FakeLiveHints();
    private const string Mistborn = "9780765311788";
    private const string ThreeBody = "9780765377067";
    private const string CoverUrl = "https://covers.openlibrary.org/b/id/15134395.jpg";

    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly FakeMetadataSource _source = new FakeMetadataSource();
    private readonly FakeCoverService _covers = new FakeCoverService();
    private readonly FakeCoverQueue _coverQueue = new FakeCoverQueue();
    private readonly FakeLogService _log = new FakeLogService();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly LookupWorker _worker;
    private readonly long _library;

    public LookupWorkerTests()
    {
        _library = ImportRepositoryTests.AddLibrary(_db);
        _worker = new LookupWorker(_source, new LookupRepository(_db.ConnectionManager), new ImportRepository(_db.ConnectionManager),
            _covers, _coverQueue, new ServerConfig(), _log, _time, _hints);
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Match_FillsTheGaps()
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.epub", Mistborn);
        _source.Matches[Mistborn] = Match(Mistborn);

        LookupRunSummary summary = await _worker.RunOnce(Token);

        Assert.Equal(1, summary.Matched);
        Assert.Equal("Kelsier finds himself a Mistborn.", Query($"SELECT description FROM book WHERE id = {ids.BookId}"));
        Assert.Equal("Tor|2006|541", Query($"SELECT publisher || '|' || published_year || '|' || page_count FROM edition WHERE id = {ids.EditionId}"));
        Assert.Equal("matched", State(ids));
        Assert.Equal(_time.NowMs.ToString(), Query($"SELECT lookup_at FROM edition WHERE id = {ids.EditionId}"));
        // Sci-Fi through the alias list, "comedy drama" kept in title case, the "Fantasy"
        // subject a genre; the rest tags.
        Assert.Equal("Comedy Drama,Fantasy,Science Fiction", Names("genre", ids.BookId));
        Assert.Equal("Fiction,Magic", Names("tag", ids.BookId));
        Assert.Equal(new HashSet<long> { ids.BookId }, _hints.Updated);
    }

    [Fact]
    public async Task Match_NeverReplacesWhatTheFileHad()
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.epub", Mistborn, description: "From the file.",
            publisher: "Gollancz", pageCount: 600, genre: "Horror", tag: "Mine");
        _source.Matches[Mistborn] = Match(Mistborn);

        await _worker.RunOnce(Token);

        Assert.Equal("From the file.", Query($"SELECT description FROM book WHERE id = {ids.BookId}"));
        Assert.Equal("Gollancz|2006|600", Query($"SELECT publisher || '|' || published_year || '|' || page_count FROM edition WHERE id = {ids.EditionId}"));
        Assert.Equal("Horror", Names("genre", ids.BookId));
        Assert.Equal("Mine", Names("tag", ids.BookId));
        Assert.Equal("Way of Kings", Query($"SELECT title FROM book WHERE id = {ids.BookId}"));
    }

    [Fact]
    public async Task Match_NoEmbeddedCover_DownloadsTheSourcesCover()
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.epub", Mistborn);
        _source.Matches[Mistborn] = Match(Mistborn, CoverUrl);
        byte[] image = { 1, 2, 3 };
        _source.Covers[CoverUrl] = new CoverDownload { Bytes = image };

        await _worker.RunOnce(Token);

        Assert.Equal(new[] { CoverUrl }, _source.CoverRequests);
        Assert.Same(image, Assert.Single(_covers.Stored));
        Assert.Equal("online|" + new string('a', 32), Query($"SELECT c.source || '|' || c.public_id FROM edition e JOIN cover c ON c.id = e.cover_id WHERE e.id = {ids.EditionId}"));
        Assert.Equal(new string('a', 32), Assert.Single(_coverQueue.Queued).PublicId);
    }

    [Fact]
    public async Task Match_EmbeddedCover_IsKept_AndNothingIsDownloaded()
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.epub", Mistborn, withCover: true);
        _source.Matches[Mistborn] = Match(Mistborn, CoverUrl);

        await _worker.RunOnce(Token);

        Assert.Empty(_source.CoverRequests);
        Assert.Equal("embedded", Query($"SELECT c.source FROM edition e JOIN cover c ON c.id = e.cover_id WHERE e.id = {ids.EditionId}"));
        Assert.Equal("matched", State(ids));
    }

    [Fact]
    public async Task CoverDownloadFails_FillsTheRest_AndRetriesTheCoverLater()
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.epub", Mistborn);
        _source.Matches[Mistborn] = Match(Mistborn, CoverUrl);
        _source.Covers[CoverUrl] = new CoverDownload { Failed = true };

        LookupRunSummary first = await _worker.RunOnce(Token);

        Assert.Equal(1, first.Failed);
        Assert.Equal("failed", State(ids));
        Assert.Equal("Tor", Query($"SELECT publisher FROM edition WHERE id = {ids.EditionId}"));

        _source.Covers[CoverUrl] = new CoverDownload { Bytes = new byte[] { 9 } };
        LookupRunSummary second = await _worker.RunOnce(Token);

        Assert.Equal(1, second.Retried);
        Assert.Equal(1, second.Matched);
        Assert.Equal("matched", State(ids));
        Assert.Equal("1", Query("SELECT COUNT(*) FROM cover"));
        Assert.Equal("Comedy Drama,Fantasy,Science Fiction", Names("genre", ids.BookId));
    }

    [Fact]
    public async Task UndecodableCover_StillMatches_WithThePlaceholder()
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.epub", Mistborn);
        _source.Matches[Mistborn] = Match(Mistborn, CoverUrl);
        _source.Covers[CoverUrl] = new CoverDownload { Bytes = new byte[] { 0 } };
        _covers.NextCover = null;

        await _worker.RunOnce(Token);

        Assert.Equal("matched", State(ids));
        Assert.Equal("", Query($"SELECT cover_id FROM edition WHERE id = {ids.EditionId}"));
        Assert.Contains(_log.Entries, e => e.Severity == LogSeverity.Warn && e.Message.Contains("couldn't be read"));
        Assert.Empty(_coverQueue.Queued);
    }

    [Fact]
    public async Task NotFound_IsFinal_FailedIsRetriedNextRun()
    {
        ImportedIds missing = LookupTestBooks.Add(_db, _library, "a.epub", Mistborn);
        ImportedIds flaky = LookupTestBooks.Add(_db, _library, "b.epub", ThreeBody);
        _source.Failing.Add(ThreeBody);

        LookupRunSummary first = await _worker.RunOnce(Token);

        Assert.Equal(1, first.NotFound);
        Assert.Equal(1, first.Failed);
        Assert.False(first.SourceUnavailable);
        Assert.Equal("not_found", State(missing));
        Assert.Equal("failed", State(flaky));

        _source.Failing.Clear();
        _source.Matches[ThreeBody] = Match(ThreeBody);
        LookupRunSummary second = await _worker.RunOnce(Token);

        Assert.Equal(1, second.Retried);
        Assert.Equal(1, second.Matched);
        Assert.Equal(new[] { ThreeBody }, _source.Batches[1]);
        Assert.Equal("not_found", State(missing));
        Assert.Equal("matched", State(flaky));
    }

    [Fact]
    public async Task WorksThroughEverythingPending_InBatches()
    {
        _source.MaxBatch = 2;
        for (int i = 0; i < 5; i++)
        {
            LookupTestBooks.Add(_db, _library, $"{i}.epub", LookupTestBooks.Isbn(i));
        }

        LookupRunSummary summary = await _worker.RunOnce(Token);

        Assert.Equal(new[] { 2, 2, 1 }, _source.Batches.Select(b => b.Count));
        Assert.Equal(5, summary.NotFound);
        Assert.Equal("0", Query("SELECT COUNT(*) FROM edition WHERE lookup_state = 'pending'"));
    }

    [Fact]
    public async Task WholeBatchFails_StopsTheRun_AndLeavesTheRestPending()
    {
        _source.MaxBatch = 2;
        for (int i = 0; i < 5; i++)
        {
            LookupTestBooks.Add(_db, _library, $"{i}.epub", LookupTestBooks.Isbn(i));
        }
        _source.FailEverything = true;

        LookupRunSummary summary = await _worker.RunOnce(Token);

        Assert.True(summary.SourceUnavailable);
        Assert.Single(_source.Batches);
        Assert.Equal("2", Query("SELECT COUNT(*) FROM edition WHERE lookup_state = 'failed'"));
        Assert.Equal("3", Query("SELECT COUNT(*) FROM edition WHERE lookup_state = 'pending'"));
        Assert.Contains(_log.Entries, e => e.Severity == LogSeverity.Info && e.Message.Contains("stopped until after the next scan"));
    }

    [Fact]
    public async Task CopiesSharingAnIsbn_AreAskedForOnce_AndBothFilled()
    {
        ImportedIds first = LookupTestBooks.Add(_db, _library, "a.epub", Mistborn);
        ImportedIds copy = LookupTestBooks.Add(_db, _library, "copy/a.epub", Mistborn);
        _source.Matches[Mistborn] = Match(Mistborn);

        LookupRunSummary summary = await _worker.RunOnce(Token);

        Assert.Equal(new[] { Mistborn }, Assert.Single(_source.Batches));
        Assert.Equal(2, summary.Matched);
        Assert.Equal("matched", State(first));
        Assert.Equal("matched", State(copy));
    }

    [Fact]
    public async Task NoIsbn_AndComics_AreNeverLookedUp()
    {
        ImportedIds noIsbn = LookupTestBooks.Add(_db, _library, "a.pdf", null);
        long comics = new LibraryRepository(_db.ConnectionManager).Add(new LibraryData { Name = "Manga", RootPath = "/m", Type = LibraryType.Comics });
        ImportedIds comic = LookupTestBooks.Add(_db, comics, "v01.cbz", Mistborn);

        LookupRunSummary summary = await _worker.RunOnce(Token);

        Assert.Empty(_source.Batches);
        Assert.Equal(0, summary.Total);
        Assert.Equal("no_isbn", State(noIsbn));
        Assert.Equal("pending", State(comic));
    }

    [Fact]
    public async Task Summary_IsLogged_OnlyWhenSomethingWasLookedUp()
    {
        await _worker.RunOnce(Token);
        Assert.Empty(_log.Entries);

        LookupTestBooks.Add(_db, _library, "a.epub", Mistborn);
        _source.Matches[Mistborn] = Match(Mistborn);
        await _worker.RunOnce(Token);

        Assert.Contains(_log.Entries, e => e.Severity == LogSeverity.Info
            && e.Message.StartsWith("Looked up 1 editions on Open Library") && e.Message.EndsWith("1 matched, 0 not found, 0 failed"));
    }

    private static MetadataMatch Match(string isbn, string coverUrl = null)
    {
        MetadataMatch match = new MetadataMatch
        {
            Isbn = isbn,
            EditionKey = "/books/OL3418158M",
            Description = "Kelsier finds himself a Mistborn.",
            Publisher = "Tor",
            PublishYear = 2006,
            PageCount = 541,
            CoverUrl = coverUrl,
        };
        match.Genres.AddRange(new[] { "Sci-Fi", "comedy drama" });
        match.Subjects.AddRange(new[] { "Fiction", "Fantasy", "Magic", "fiction" });
        return match;
    }

    private string State(ImportedIds ids)
    {
        return Query($"SELECT lookup_state FROM edition WHERE id = {ids.EditionId}");
    }

    private string Names(string table, long bookId)
    {
        return Query($"SELECT group_concat(name, ',') FROM (SELECT t.name FROM book_{table} l JOIN {table} t ON t.id = l.{table}_id WHERE l.book_id = {bookId} ORDER BY t.name)");
    }

    private string Query(string sql)
    {
        return ImportRepositoryTests.Query(_db, sql);
    }
}

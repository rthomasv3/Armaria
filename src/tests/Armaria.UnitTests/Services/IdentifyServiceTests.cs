using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Metadata.Models;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.DataAccess;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

// Identify and Refresh over the real repositories (in-memory SQLite) and a fake source.
public sealed class IdentifyServiceTests : IDisposable
{
    private readonly FakeLiveHints _hints = new FakeLiveHints();
    private const string Key = "/books/OL3418158M";
    private const string CoverUrl = "https://covers.openlibrary.org/b/id/15134395.jpg";

    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly FakeMetadataSource _source = new FakeMetadataSource();
    private readonly FakeCoverService _covers = new FakeCoverService();
    private readonly FakeCoverQueue _coverQueue = new FakeCoverQueue();
    private readonly FakeLookupQueue _lookups = new FakeLookupQueue();
    private readonly IdentifyService _identify;
    private readonly long _library;
    private readonly UserData _user = new UserData { Username = "user", PasswordHash = "h", Role = UserRole.User };

    public IdentifyServiceTests()
    {
        _library = ImportRepositoryTests.AddLibrary(_db);
        _user.Id = new UserRepository(_db.ConnectionManager).Add(_user);
        ImportRepository imports = new ImportRepository(_db.ConnectionManager);
        MetadataService metadata = new MetadataService(new MetadataRepository(_db.ConnectionManager), imports, _lookups, new FakeTimeProvider(), _hints);
        _identify = new IdentifyService(_source, metadata, imports, _covers, _coverQueue, new FakeLogService());
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Identify_ReplacesWhatTheSourceHas_KeepsAuthorsSeriesAndTags()
    {
        ImportedIds ids = new ImportRepository(_db.ConnectionManager).Import(ImportRepositoryTests.NewBook(_library, "a.epub", "Brandon Sanderson", "The Mistborn Saga"));
        _source.Records[Key] = Record();

        IdentifyResult result = await _identify.Identify(ids.BookId, null, _user, Key, false, Token);

        Assert.Equal(IdentifyStatus.Success, result.Status);
        BookDetailsData book = result.Book;
        Assert.Equal("Mistborn|Mistborn|The Final Empire|Kelsier and Vin.", $"{book.Title}|{book.SortTitle}|{book.Subtitle}|{book.Description}");
        Assert.Equal(new[] { "Brandon Sanderson|aut" }, book.Contributors.Select(c => $"{c.Name}|{c.Role}"));
        Assert.Equal("The Mistborn Saga|1.5", $"{book.Series[0].Name}|{book.Series[0].Position}");
        // Replaced by the source's: its genre name in title case, plus the "Fantasy" subject.
        Assert.Equal(new[] { "Fantasy", "High Fantasy" }, book.Genres);
        Assert.Equal(new[] { "Epic" }, book.Tags);
        EditionData edition = book.Editions[0].Edition;
        Assert.Equal("Tor|2006|541|9780765311788", $"{edition.Publisher}|{edition.PublishedYear}|{edition.PageCount}|{edition.Isbn}");
        Assert.Equal(LookupState.Matched, edition.LookupState);
        Assert.Equal(Key, edition.OpenLibraryKey);
        Assert.Equal(0, _lookups.Wakes);
    }

    [Fact]
    public async Task Identify_EmptyAuthorsSeriesAndTags_AreFilledFromTheSource()
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.pdf", null, description: "From the file.");
        MetadataMatch record = Record();
        record.Description = null;
        _source.Records[Key] = record;

        IdentifyResult result = await _identify.Identify(ids.BookId, null, _user, Key, false, Token);

        BookDetailsData book = result.Book;
        Assert.Equal("From the file.", book.Description);   // the source had none
        Assert.Equal(new[] { "Brandon Sanderson|aut", "Ken Liu|trl" }, book.Contributors.Select(c => $"{c.Name}|{c.Role}"));
        Assert.Equal("The Mistborn Saga|1", $"{book.Series[0].Name}|{book.Series[0].Position}");
        Assert.Equal(new[] { "Fiction", "Magic" }, book.Tags);
        Assert.Equal("9780765311788", book.Editions[0].Edition.Isbn);
    }

    [Fact]
    public async Task Identify_KeepsTheIsbn_WhenTheRecordListsIt()
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.epub", "076531178X");
        _source.Records[Key] = Record();

        IdentifyResult result = await _identify.Identify(ids.BookId, null, _user, Key, false, Token);

        Assert.Equal("076531178X", result.Book.Editions[0].Edition.Isbn);
    }

    [Fact]
    public async Task Identify_NoCover_AddsTheSourcesCover()
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.epub", null);
        _source.Records[Key] = Record(CoverUrl);
        _source.Covers[CoverUrl] = new CoverDownload { Bytes = new byte[] { 1 } };

        await _identify.Identify(ids.BookId, null, _user, Key, false, Token);

        Assert.Equal("online", Query($"SELECT c.source FROM edition e JOIN cover c ON c.id = e.cover_id WHERE e.id = {ids.EditionId}"));
        Assert.Single(_coverQueue.Queued);
    }

    [Fact]
    public async Task Identify_ExistingCover_IsKeptUnlessReplaceCover()
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.epub", null, withCover: true);
        _source.Records[Key] = Record(CoverUrl);
        _source.Covers[CoverUrl] = new CoverDownload { Bytes = new byte[] { 1 } };

        await _identify.Identify(ids.BookId, null, _user, Key, false, Token);
        Assert.Empty(_source.CoverRequests);
        Assert.Equal("embedded", CoverSource(ids));

        await _identify.Identify(ids.BookId, null, _user, Key, true, Token);
        Assert.Equal("online", CoverSource(ids));
    }

    [Fact]
    public async Task Identify_CoverDownloadFails_ChangesNothing()
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.epub", null);
        _source.Records[Key] = Record(CoverUrl);
        _source.Covers[CoverUrl] = new CoverDownload { Failed = true };

        IdentifyResult result = await _identify.Identify(ids.BookId, null, _user, Key, true, Token);

        Assert.Equal(IdentifyStatus.SourceUnavailable, result.Status);
        Assert.Equal("Way of Kings", Query($"SELECT title FROM book WHERE id = {ids.BookId}"));
    }

    [Fact]
    public async Task Identify_Problems()
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.epub", null);
        _source.Records[Key] = Record();

        Assert.Equal(IdentifyStatus.InvalidKey, (await _identify.Identify(ids.BookId, null, _user, "/works/OL1W", false, Token)).Status);
        Assert.Equal(IdentifyStatus.NotAtSource, (await _identify.Identify(ids.BookId, null, _user, "/books/OL9M", false, Token)).Status);
        Assert.Equal(IdentifyStatus.NotFound, (await _identify.Identify(999, null, _user, Key, false, Token)).Status);
        Assert.Equal(IdentifyStatus.NotFound, (await _identify.Identify(ids.BookId, 999, _user, Key, false, Token)).Status);
        _source.FailEverything = true;
        Assert.Equal(IdentifyStatus.SourceUnavailable, (await _identify.Identify(ids.BookId, null, _user, Key, false, Token)).Status);
        Assert.Equal("Way of Kings", Query($"SELECT title FROM book WHERE id = {ids.BookId}"));
    }

    [Fact]
    public async Task Identify_TwoEditions_NeedsTheEditionNamed()
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.epub", null);
        ImportData second = new ImportData
        {
            Format = FileFormat.Epub,
            ExistingBookId = ids.BookId,
            StoredFile = new StoredFileData { LibraryId = _library, RelativePath = "b.epub", Sha256 = "b", KoreaderMd5 = "m", SizeBytes = 1, ModifiedAt = 1 },
            Edition = new EditionData { Name = "Deluxe", LookupState = LookupState.NoIsbn },
        };
        long deluxe = new ImportRepository(_db.ConnectionManager).Import(second).EditionId;
        _source.Records[Key] = Record();

        Assert.Equal(IdentifyStatus.EditionRequired, (await _identify.Identify(ids.BookId, null, _user, Key, false, Token)).Status);

        IdentifyResult result = await _identify.Identify(ids.BookId, deluxe, _user, Key, false, Token);
        Assert.Equal("Tor", result.Book.Editions.Single(e => e.Edition.Id == deluxe).Edition.Publisher);
        Assert.Null(result.Book.Editions.Single(e => e.Edition.Id == ids.EditionId).Edition.Publisher);
    }

    [Fact]
    public async Task Refresh_UsesTheRememberedKey_ThenTheIsbn()
    {
        ImportedIds keyed = LookupTestBooks.Add(_db, _library, "a.epub", null);
        _source.Records[Key] = Record();
        await _identify.Identify(keyed.BookId, null, _user, Key, false, Token);
        new MetadataService(new MetadataRepository(_db.ConnectionManager), new ImportRepository(_db.ConnectionManager), _lookups, new FakeTimeProvider(), _hints)
            .UpdateBook(keyed.BookId, _user, new BookEdit { Title = "Edited" });

        IdentifyResult refreshed = await _identify.Refresh(keyed.BookId, null, _user, false, Token);
        Assert.Equal("Mistborn", refreshed.Book.Title);
        Assert.Equal(new[] { Key, Key }, _source.RecordRequests);

        ImportedIds byIsbn = LookupTestBooks.Add(_db, _library, "b.epub", "9780765311788");
        _source.Matches["9780765311788"] = Record();
        IdentifyResult viaIsbn = await _identify.Refresh(byIsbn.BookId, null, _user, false, Token);
        Assert.Equal("Mistborn", viaIsbn.Book.Title);
        Assert.Equal(Key, viaIsbn.Book.Editions[0].Edition.OpenLibraryKey);

        ImportedIds nothing = LookupTestBooks.Add(_db, _library, "c.pdf", null);
        Assert.Equal(IdentifyStatus.NothingToRefresh, (await _identify.Refresh(nothing.BookId, null, _user, false, Token)).Status);
    }

    [Fact]
    public async Task Search_ValidatesAndPassesThrough()
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.epub", null);
        _source.Candidates.Add(new MetadataCandidate { EditionKey = Key, Title = "Mistborn" });

        IdentifyResult result = await _identify.Search(ids.BookId, _user, " Mistborn ", " Sanderson ", null, Token);
        Assert.Equal(IdentifyStatus.Success, result.Status);
        Assert.Equal(Key, Assert.Single(result.Candidates).EditionKey);
        Assert.Equal(("Mistborn", "Sanderson", (string)null), _source.Searches[0]);

        await _identify.Search(ids.BookId, _user, null, null, "0-7653-1178-X", Token);
        Assert.Equal((null, null, "076531178X"), _source.Searches[1]);

        Assert.Equal(IdentifyStatus.InvalidSearch, (await _identify.Search(ids.BookId, _user, " ", "x", null, Token)).Status);
        Assert.Equal(IdentifyStatus.InvalidSearch, (await _identify.Search(ids.BookId, _user, "T", null, "123", Token)).Status);
        Assert.Equal(IdentifyStatus.NotFound, (await _identify.Search(999, _user, "T", null, null, Token)).Status);
        _source.FailEverything = true;
        Assert.Equal(IdentifyStatus.SourceUnavailable, (await _identify.Search(ids.BookId, _user, "T", null, null, Token)).Status);
    }

    private static MetadataMatch Record(string coverUrl = null)
    {
        MetadataMatch match = new MetadataMatch
        {
            EditionKey = Key,
            Title = "Mistborn",
            Subtitle = "The Final Empire",
            Series = "The Mistborn Saga #1",
            Description = "Kelsier and Vin.",
            Publisher = "Tor",
            PublishYear = 2006,
            PageCount = 541,
            CoverUrl = coverUrl,
        };
        match.Isbns.AddRange(new[] { "9780765311788", "076531178X" });
        match.Authors.Add("Brandon Sanderson");
        match.Contributors.Add(new MetadataContributor { Name = "Ken Liu", Role = "trl" });
        match.Genres.Add("high fantasy");
        match.Subjects.AddRange(new[] { "Fiction", "Fantasy", "Magic" });
        return match;
    }

    private string CoverSource(ImportedIds ids)
    {
        return Query($"SELECT c.source FROM edition e JOIN cover c ON c.id = e.cover_id WHERE e.id = {ids.EditionId}");
    }

    private string Query(string sql)
    {
        return ImportRepositoryTests.Query(_db, sql);
    }
}

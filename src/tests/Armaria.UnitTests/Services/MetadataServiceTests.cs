using System;
using System.Collections.Generic;
using System.Linq;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.DataAccess;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

// The service over the real repositories on in-memory SQLite, so validation, the write
// path and the visibility filter are tested together.
public sealed class MetadataServiceTests : IDisposable
{
    private readonly FakeLiveHints _hints = new FakeLiveHints();
    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly FakeLookupQueue _lookups = new FakeLookupQueue();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly MetadataService _service;
    private readonly long _library;
    private readonly UserData _alice;
    private readonly UserData _bob;

    public MetadataServiceTests()
    {
        _library = ImportRepositoryTests.AddLibrary(_db);
        _service = new MetadataService(new MetadataRepository(_db.ConnectionManager), new ImportRepository(_db.ConnectionManager), _lookups, _time, _hints);
        UserRepository users = new UserRepository(_db.ConnectionManager);
        _alice = new UserData { Username = "alice", PasswordHash = "h", Role = UserRole.User };
        _alice.Id = users.Add(_alice);
        _bob = new UserData { Username = "bob", PasswordHash = "h", Role = UserRole.User };
        _bob.Id = users.Add(_bob);
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    [Fact]
    public void GetBook_ShowsEverything_WithOnlyVisibleEditions()
    {
        ImportedIds ids = new ImportRepository(_db.ConnectionManager).Import(ImportRepositoryTests.NewBook(_library, "a.epub", "Brandon Sanderson", "The Stormlight Archive"));
        long privateEdition = AddEdition(ids.BookId, "b.epub", "Collector's Edition", _bob.Id);

        BookDetailsData book = _service.GetBook(ids.BookId, _alice);

        Assert.Equal("Way of Kings", book.Title);
        ContributorData author = Assert.Single(book.Contributors);
        Assert.Equal("Brandon Sanderson|Sanderson, Brandon|aut", $"{author.Name}|{author.SortName}|{author.Role}");
        Assert.Equal("The Stormlight Archive|1.5", $"{book.Series[0].Name}|{book.Series[0].Position}");
        Assert.Equal(new[] { "Fantasy" }, book.Genres);
        Assert.Equal(new[] { "Epic" }, book.Tags);
        EditionDetailsData edition = Assert.Single(book.Editions);
        Assert.Equal(ids.EditionId, edition.Edition.Id);
        Assert.Equal(FileFormat.Epub, Assert.Single(edition.Files).Format);

        Assert.Equal(2, _service.GetBook(ids.BookId, _bob).Editions.Count);
        Assert.Contains(_service.GetBook(ids.BookId, _bob).Editions, e => e.Edition.Id == privateEdition);
    }

    [Fact]
    public void GetBook_OnlySomeoneElsesPrivateEditions_IsNotFound()
    {
        ImportData data = ImportRepositoryTests.NewBook(_library, "a.epub", "A", "S", privateTo: _bob.Id);
        ImportedIds ids = new ImportRepository(_db.ConnectionManager).Import(data);

        Assert.Null(_service.GetBook(ids.BookId, _alice));
        Assert.NotNull(_service.GetBook(ids.BookId, _bob));
        Assert.Null(_service.GetBook(999, _bob));
    }

    [Fact]
    public void UpdateBook_ReplacesEverything_AndNormalizes()
    {
        ImportedIds ids = new ImportRepository(_db.ConnectionManager).Import(ImportRepositoryTests.NewBook(_library, "a.epub", "Brandon Sanderson", "The Stormlight Archive"));
        _time.Advance(TimeSpan.FromMinutes(1));

        MetadataResult result = _service.UpdateBook(ids.BookId, _alice, new BookEdit
        {
            Title = "  The Way of Kings ",
            Subtitle = " ",
            Description = "First paragraph.\r\n\r\nSecond.  ",
            Contributors = new List<ContributorEdit>
            {
                new ContributorEdit { Name = "Brandon Sanderson" },
                new ContributorEdit { Name = "brandon sanderson", Role = "AUT" },
                new ContributorEdit { Name = "Michael Whelan", Role = "cov" },
            },
            Series = new List<SeriesEdit> { new SeriesEdit { Name = "The Cosmere", Position = null }, new SeriesEdit { Name = "the cosmere", Position = 3 } },
            Genres = new List<string> { "Sci-Fi", "science fiction", "High Fantasy" },
            Tags = new List<string> { " Magic ", "magic" },
        });

        Assert.Equal(MetadataStatus.Success, result.Status);
        BookDetailsData book = result.Book;
        Assert.Equal("The Way of Kings", book.Title);
        Assert.Equal("Way of Kings, The", book.SortTitle);
        Assert.Null(book.Subtitle);
        Assert.Equal("First paragraph.\n\nSecond.", book.Description);
        Assert.Equal(new[] { "Brandon Sanderson|aut", "Michael Whelan|cov" }, book.Contributors.Select(c => $"{c.Name}|{c.Role}"));
        Assert.Equal("Whelan, Michael", book.Contributors[1].SortName);
        Assert.Equal("The Cosmere|", $"{Assert.Single(book.Series).Name}|{book.Series[0].Position}");
        Assert.Equal("Cosmere, The", book.Series[0].SortName);
        Assert.Equal(new[] { "High Fantasy", "Science Fiction" }, book.Genres);
        Assert.Equal(new[] { "Magic" }, book.Tags);
        Assert.Equal(_time.NowMs, book.UpdatedAt);
    }

    [Fact]
    public void UpdateBook_SortTitleGiven_IsKept()
    {
        ImportedIds ids = new ImportRepository(_db.ConnectionManager).Import(ImportRepositoryTests.NewBook(_library, "a.epub", "A", "S"));

        MetadataResult result = _service.UpdateBook(ids.BookId, _alice, new BookEdit { Title = "The Hobbit", SortTitle = "Hobbit" });

        Assert.Equal("Hobbit", result.Book.SortTitle);
        Assert.Empty(result.Book.Contributors);
    }

    [Fact]
    public void Saves_SendABooksHint_InvalidOnesDont()
    {
        ImportedIds ids = new ImportRepository(_db.ConnectionManager).Import(ImportRepositoryTests.NewBook(_library, "a.epub", "A", "S"));

        _service.UpdateBook(ids.BookId, _alice, new BookEdit { Title = "" });
        Assert.Empty(_hints.Updated);

        _service.UpdateBook(ids.BookId, _alice, new BookEdit { Title = "The Hobbit" });
        Assert.Equal(new HashSet<long> { ids.BookId }, _hints.Updated);

        _hints.Updated.Clear();
        _service.UpdateEdition(ids.BookId, ids.EditionId, _alice, new EditionEdit { Publisher = "Tor" });
        Assert.Equal(new HashSet<long> { ids.BookId }, _hints.Updated);
    }

    [Fact]
    public void UpdateBook_DeletesNamesNothingUses_KeepsSharedOnes()
    {
        ImportRepository imports = new ImportRepository(_db.ConnectionManager);
        ImportedIds first = imports.Import(ImportRepositoryTests.NewBook(_library, "a.epub", "Brandon Sanderson", "Stormlight"));
        ImportData other = ImportRepositoryTests.NewBook(_library, "b.epub", "Robin Hobb", "Farseer", title: "Assassin's Apprentice");
        other.Genres.Clear();
        other.Genres.Add("Fantasy");
        imports.Import(other);

        _service.UpdateBook(first.BookId, _alice, new BookEdit { Title = "Way of Kings" });

        Assert.Equal("Robin Hobb", Query("SELECT group_concat(name) FROM person"));
        Assert.Equal("Farseer", Query("SELECT group_concat(name) FROM series"));
        Assert.Equal("Fantasy", Query("SELECT group_concat(name) FROM genre"));
        Assert.Equal("Epic", Query("SELECT group_concat(name) FROM tag"));
    }

    [Fact]
    public void UpdateBook_ExistingPerson_KeepsTheirSortName()
    {
        ImportRepository imports = new ImportRepository(_db.ConnectionManager);
        ImportData data = ImportRepositoryTests.NewBook(_library, "a.epub", "Brandon Sanderson", "S");
        data.Contributors[0].SortName = "Custom Sort";
        ImportedIds ids = imports.Import(data);

        MetadataResult result = _service.UpdateBook(ids.BookId, _alice, new BookEdit
        {
            Title = "X",
            Contributors = new List<ContributorEdit> { new ContributorEdit { Name = "BRANDON SANDERSON", Role = "aut" } },
        });

        Assert.Equal("Brandon Sanderson|Custom Sort", $"{result.Book.Contributors[0].Name}|{result.Book.Contributors[0].SortName}");
    }

    public static IEnumerable<object[]> InvalidBookEdits()
    {
        yield return new object[] { new BookEdit { Title = " " }, MetadataStatus.InvalidTitle };
        yield return new object[] { new BookEdit { Title = new string('t', 501) }, MetadataStatus.InvalidTitle };
        yield return new object[] { new BookEdit { Title = "T", Subtitle = new string('s', 501) }, MetadataStatus.TextTooLong };
        yield return new object[] { new BookEdit { Title = "T", Description = new string('d', 100_001) }, MetadataStatus.TextTooLong };
        yield return new object[] { new BookEdit { Title = "T", Contributors = new List<ContributorEdit> { new ContributorEdit { Name = "" } } }, MetadataStatus.InvalidName };
        yield return new object[] { new BookEdit { Title = "T", Contributors = new List<ContributorEdit> { null } }, MetadataStatus.InvalidName };
        yield return new object[] { new BookEdit { Title = "T", Contributors = new List<ContributorEdit> { new ContributorEdit { Name = "A", Role = "author" } } }, MetadataStatus.InvalidRole };
        yield return new object[] { new BookEdit { Title = "T", Series = new List<SeriesEdit> { new SeriesEdit { Name = "S", Position = -1 } } }, MetadataStatus.InvalidPosition };
        yield return new object[] { new BookEdit { Title = "T", Series = new List<SeriesEdit> { new SeriesEdit { Name = "S", Position = double.NaN } } }, MetadataStatus.InvalidPosition };
        yield return new object[] { new BookEdit { Title = "T", Genres = new List<string> { new string('g', 201) } }, MetadataStatus.InvalidName };
        yield return new object[] { new BookEdit { Title = "T", Tags = new List<string> { "" } }, MetadataStatus.InvalidName };
    }

    [Theory]
    [MemberData(nameof(InvalidBookEdits))]
    public void UpdateBook_Invalid_ChangesNothing(BookEdit edit, MetadataStatus expected)
    {
        ImportedIds ids = new ImportRepository(_db.ConnectionManager).Import(ImportRepositoryTests.NewBook(_library, "a.epub", "A", "S"));

        MetadataResult result = _service.UpdateBook(ids.BookId, _alice, edit);

        Assert.Equal(expected, result.Status);
        Assert.Null(result.Book);
        Assert.Equal("Way of Kings", Query($"SELECT title FROM book WHERE id = {ids.BookId}"));
    }

    [Fact]
    public void UpdateBook_NotVisible_IsNotFound()
    {
        ImportedIds ids = new ImportRepository(_db.ConnectionManager).Import(ImportRepositoryTests.NewBook(_library, "a.epub", "A", "S", privateTo: _bob.Id));

        Assert.Equal(MetadataStatus.NotFound, _service.UpdateBook(ids.BookId, _alice, new BookEdit { Title = "Mine now" }).Status);
        Assert.Equal("Way of Kings", Query($"SELECT title FROM book WHERE id = {ids.BookId}"));
    }

    [Fact]
    public void UpdateEdition_ReplacesItsFields()
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.epub", "9780765311788", publisher: "Tor", pageCount: 541);

        MetadataResult result = _service.UpdateEdition(ids.BookId, ids.EditionId, _alice, new EditionEdit
        {
            Publisher = " Gollancz ",
            PublishedYear = 2009,
            Isbn = "978-0-7653-1178-8",
            Language = "en",
            PageCount = null,
        });

        Assert.Equal(MetadataStatus.Success, result.Status);
        EditionData edition = Assert.Single(result.Book.Editions).Edition;
        Assert.Equal("Gollancz|2009|9780765311788|en|", $"{edition.Publisher}|{edition.PublishedYear}|{edition.Isbn}|{edition.Language}|{edition.PageCount}");
        // Same ISBN (just written with hyphens): the lookup isn't restarted.
        Assert.Equal(LookupState.Pending, edition.LookupState);
        Assert.Equal(0, _lookups.Wakes);
    }

    [Fact]
    public void UpdateEdition_NewIsbn_StartsTheLookupOver()
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.epub", "9780765311788");
        new LookupRepository(_db.ConnectionManager).SetState(new[] { ids.EditionId }, LookupState.NotFound, 5);

        MetadataResult result = _service.UpdateEdition(ids.BookId, ids.EditionId, _alice, new EditionEdit { Isbn = "9780765326355" });

        Assert.Equal(LookupState.Pending, result.Book.Editions[0].Edition.LookupState);
        Assert.Equal("", Query($"SELECT IFNULL(lookup_at, '') FROM edition WHERE id = {ids.EditionId}"));
        Assert.Equal(1, _lookups.Wakes);
    }

    [Fact]
    public void UpdateEdition_IsbnCleared_IsNoIsbn()
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.epub", "9780765311788");

        MetadataResult result = _service.UpdateEdition(ids.BookId, ids.EditionId, _alice, new EditionEdit { Isbn = "" });

        Assert.Null(result.Book.Editions[0].Edition.Isbn);
        Assert.Equal(LookupState.NoIsbn, result.Book.Editions[0].Edition.LookupState);
        Assert.Equal(0, _lookups.Wakes);
    }

    [Theory]
    [InlineData(999, null, null, MetadataStatus.InvalidYear)]
    [InlineData(3000, null, null, MetadataStatus.InvalidYear)]
    [InlineData(null, 0, null, MetadataStatus.InvalidPageCount)]
    [InlineData(null, 100_001, null, MetadataStatus.InvalidPageCount)]
    [InlineData(null, null, "9780765311789", MetadataStatus.InvalidIsbn)]
    [InlineData(null, null, "0000000000", MetadataStatus.InvalidIsbn)]
    public void UpdateEdition_Invalid(int? year, int? pages, string isbn, MetadataStatus expected)
    {
        ImportedIds ids = LookupTestBooks.Add(_db, _library, "a.epub", "9780765311788");

        MetadataResult result = _service.UpdateEdition(ids.BookId, ids.EditionId, _alice, new EditionEdit { PublishedYear = year, PageCount = pages, Isbn = isbn });

        Assert.Equal(expected, result.Status);
        Assert.Equal("9780765311788", Query($"SELECT isbn FROM edition WHERE id = {ids.EditionId}"));
    }

    [Fact]
    public void UpdateEdition_WrongBook_OrNotVisible_IsNotFound()
    {
        ImportedIds first = LookupTestBooks.Add(_db, _library, "a.epub", "9780765311788");
        ImportedIds second = LookupTestBooks.Add(_db, _library, "b.epub", "9780765326355");
        long hidden = AddEdition(first.BookId, "c.epub", "Deluxe", _bob.Id);

        Assert.Equal(MetadataStatus.NotFound, _service.UpdateEdition(second.BookId, first.EditionId, _alice, new EditionEdit()).Status);
        Assert.Equal(MetadataStatus.NotFound, _service.UpdateEdition(first.BookId, hidden, _alice, new EditionEdit()).Status);
        Assert.Equal(MetadataStatus.Success, _service.UpdateEdition(first.BookId, hidden, _bob, new EditionEdit()).Status);
    }

    private long AddEdition(long bookId, string path, string name, long? privateTo)
    {
        ImportData data = new ImportData
        {
            Format = FileFormat.Epub,
            ExistingBookId = bookId,
            StoredFile = new StoredFileData { LibraryId = _library, RelativePath = path, Sha256 = path, KoreaderMd5 = "m", SizeBytes = 1, ModifiedAt = 1 },
            Edition = new EditionData { Name = name, PrivateToUserId = privateTo, LookupState = LookupState.NoIsbn },
        };
        return new ImportRepository(_db.ConnectionManager).Import(data).EditionId;
    }

    private string Query(string sql)
    {
        return ImportRepositoryTests.Query(_db, sql);
    }
}

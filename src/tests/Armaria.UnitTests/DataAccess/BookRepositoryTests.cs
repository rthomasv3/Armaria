using System.Collections.Generic;
using System.Linq;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

public sealed class BookRepositoryTests
{
    // The whole library, by title, as the old unpaged listing returned it.
    private static List<BookSummaryData> List(BookRepository books, long libraryId, long userId, bool includeMissing)
    {
        return books.ListPage(new BookQuery { UserId = userId, LibraryId = libraryId, IncludeMissing = includeMissing, Limit = 500 }).Books;
    }

    [Fact]
    public void List_AuthorsInOrderAndSeries()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long libraryId = ImportRepositoryTests.AddLibrary(db);
        ImportData data = ImportRepositoryTests.NewBook(libraryId, "a.epub", "First Author", "Series One");
        data.Contributors.Add(new ContributorData { Name = "Second Author", SortName = "Author, Second", Role = "aut" });
        data.Contributors.Add(new ContributorData { Name = "An Illustrator", SortName = "Illustrator, An", Role = "ill" });
        new ImportRepository(db.ConnectionManager).Import(data);

        BookSummaryData book = Assert.Single(List(new BookRepository(db.ConnectionManager), libraryId, 1, false));

        Assert.Equal(new[] { "First Author", "Second Author" }, book.Authors);
        SeriesEntryData series = Assert.Single(book.Series);
        Assert.Equal("Series One", series.Name);
        Assert.Equal(1.5, series.Position);
    }

    [Fact]
    public void List_OnlyThatLibrary()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long first = ImportRepositoryTests.AddLibrary(db);
        long second = new LibraryRepository(db.ConnectionManager).Add(new LibraryData { Name = "Other", RootPath = "/o", Type = LibraryType.Books });
        new ImportRepository(db.ConnectionManager).Import(ImportRepositoryTests.NewBook(first, "a.epub", "A Author", "S"));

        Assert.Empty(List(new BookRepository(db.ConnectionManager), second, 1, false));
    }

    [Fact]
    public void List_BooksWithOnlyMissingFiles_AreHiddenUnlessAskedFor()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long libraryId = ImportRepositoryTests.AddLibrary(db);
        ImportRepository imports = new ImportRepository(db.ConnectionManager);
        ImportedIds gone = imports.Import(ImportRepositoryTests.NewBook(libraryId, "gone.epub", "A Author", "S"));
        ImportedIds here = imports.Import(ImportRepositoryTests.NewBook(libraryId, "here.epub", "A Author", "S"));
        ScanRepository scans = new ScanRepository(db.ConnectionManager);
        scans.MarkMissing(gone.StoredFileId, 5);
        BookRepository books = new BookRepository(db.ConnectionManager);

        Assert.Equal(here.BookId, Assert.Single(List(books, libraryId, 1, false)).Id);
        List<BookSummaryData> all = List(books, libraryId, 1, true);
        Assert.Equal(2, all.Count);
        Assert.True(all.Single(b => b.Id == gone.BookId).Missing);
        Assert.False(all.Single(b => b.Id == here.BookId).Missing);
    }

    [Fact]
    public void List_CoverShowsOnlyOnceItsSizesAreMade()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long libraryId = ImportRepositoryTests.AddLibrary(db);
        ImportData data = ImportRepositoryTests.NewBook(libraryId, "a.epub", "A Author", "S");
        data.Cover = new CoverData { PublicId = new string('p', 32), Source = CoverSource.Embedded, Width = 1, Height = 1 };
        new ImportRepository(db.ConnectionManager).Import(data);
        BookRepository books = new BookRepository(db.ConnectionManager);

        Assert.Null(Assert.Single(List(books, libraryId, 1, false)).CoverPublicId);
        CoverRepository covers = new CoverRepository(db.ConnectionManager);
        CoverData waiting = Assert.Single(covers.GetUnprocessed());
        Assert.True(covers.MarkProcessed(waiting.Id, 5));

        Assert.Equal(new string('p', 32), Assert.Single(List(books, libraryId, 1, false)).CoverPublicId);
        Assert.Empty(covers.GetUnprocessed());
        covers.Delete(waiting.Id);
        Assert.False(covers.MarkProcessed(waiting.Id, 6));
        Assert.Null(Assert.Single(List(books, libraryId, 1, false)).CoverPublicId);
    }

    [Fact]
    public void ListFileStates_FilesWithHashAndMissing_GoneOnesLeftOut()
    {
        using InMemoryDatabase db = new InMemoryDatabase();
        ImportRepositoryTests.AddUser(db);
        long libraryId = ImportRepositoryTests.AddLibrary(db);
        long me = new UserRepository(db.ConnectionManager).Add(new UserData { Username = "me", PasswordHash = "h", Role = UserRole.User });
        ImportRepository imports = new ImportRepository(db.ConnectionManager);
        ImportedIds shared = imports.Import(ImportRepositoryTests.NewBook(libraryId, "shared.epub", "A Author", "S", title: "Shared"));
        ImportedIds mine = imports.Import(ImportRepositoryTests.NewBook(libraryId, "mine.epub", "A Author", "S", title: "Mine"));
        new ScanRepository(db.ConnectionManager).MarkMissing(mine.StoredFileId, 5);

        List<FileStateData> files = new BookRepository(db.ConnectionManager)
            .ListFileStates(new List<long> { shared.FileId, mine.FileId, 9999 }, me);

        Assert.Equal(new[] { shared.FileId, mine.FileId }, files.OrderBy(f => f.FileId).Select(f => f.FileId));
        FileStateData sharedState = files.Single(f => f.FileId == shared.FileId);
        Assert.Equal(shared.BookId, sharedState.BookId);
        Assert.Equal(shared.EditionId, sharedState.EditionId);
        Assert.Equal("s", sharedState.Sha256);
        Assert.False(sharedState.Missing);
        Assert.True(files.Single(f => f.FileId == mine.FileId).Missing);
        Assert.Empty(new BookRepository(db.ConnectionManager).ListFileStates(new List<long>(), me));
    }
}

using System.Collections.Generic;
using System.Linq;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Xunit;

namespace Armaria.UnitTests.DataAccess;

// The visibility rule in the book queries: a user sees the books in the libraries they
// can see. Two libraries: the first with "One" by Ann (Fantasy), the second with "Two" by
// Ann (Horror) and "Three" by Cy (Horror). Four users: an admin whose own switch is off,
// one who sees every library, one given the first library, and one given none.
public sealed class LibraryAccessTests : System.IDisposable
{
    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly BookRepository _books;
    private readonly long _first;
    private readonly long _second;
    private readonly long _admin;
    private readonly long _open;
    private readonly long _limited;
    private readonly long _none;
    private readonly long _one;
    private readonly long _two;
    private readonly long _three;

    public LibraryAccessTests()
    {
        _books = new BookRepository(_db.ConnectionManager);
        LibraryRepository libraries = new LibraryRepository(_db.ConnectionManager);
        _first = libraries.Add(new LibraryData { Name = "First", RootPath = "/1", Type = LibraryType.Books });
        _second = libraries.Add(new LibraryData { Name = "Second", RootPath = "/2", Type = LibraryType.Books });
        UserRepository users = new UserRepository(_db.ConnectionManager);
        _admin = users.Add(new UserData { Username = "admin", PasswordHash = "h", Role = UserRole.Admin, AllLibraries = false });
        _open = users.Add(new UserData { Username = "open", PasswordHash = "h", Role = UserRole.User });
        _limited = users.Add(new UserData { Username = "limited", PasswordHash = "h", Role = UserRole.User, AllLibraries = false },
            new List<long> { _first });
        _none = users.Add(new UserData { Username = "none", PasswordHash = "h", Role = UserRole.User, AllLibraries = false });
        _one = BookBrowseTests.Add(_db, _first, "One", authors: new[] { "Ann" }, genres: new[] { "Fantasy" });
        _two = BookBrowseTests.Add(_db, _second, "Two", authors: new[] { "Ann" }, genres: new[] { "Horror" });
        _three = BookBrowseTests.Add(_db, _second, "Three", authors: new[] { "Cy" }, genres: new[] { "Horror" });
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    [Fact]
    public void Lists_ShowTheBooksInTheLibrariesAUserCanSee()
    {
        Assert.Equal(new[] { "One", "Three", "Two" }, Titles(_admin));
        Assert.Equal(new[] { "One", "Three", "Two" }, Titles(_open));
        Assert.Equal(new[] { "One" }, Titles(_limited));
        Assert.Empty(Titles(_none));
        // Nobody: a user that isn't there sees nothing.
        Assert.Empty(Titles(9999));
    }

    [Fact]
    public void ALibraryAUserCantSee_IsEmptyToThem_WhateverTheyAskFor()
    {
        Assert.Empty(_books.ListPage(new BookQuery { UserId = _limited, LibraryId = _second, Limit = 50 }).Books);
        Assert.Empty(_books.ListPage(new BookQuery { UserId = _limited, LibraryId = _second, IncludeMissing = true, Limit = 50 }).Books);
        Assert.Empty(_books.ListPage(new BookQuery { UserId = _limited, Genre = "Horror", Limit = 50 }).Books);
        Assert.Equal(2, _books.ListPage(new BookQuery { UserId = _open, LibraryId = _second, Limit = 50 }).Books.Count);
    }

    [Fact]
    public void Counts_AndNames_FollowWhatAUserCanSee()
    {
        long ann = long.Parse(ImportRepositoryTests.Query(_db, $"SELECT person_id FROM book_contributor WHERE book_id = {_one}"));
        long cy = long.Parse(ImportRepositoryTests.Query(_db, $"SELECT person_id FROM book_contributor WHERE book_id = {_three}"));

        Assert.Equal(2, _books.GetAuthor(ann, _open).BookCount);
        Assert.Equal(1, _books.GetAuthor(ann, _limited).BookCount);
        Assert.Equal(1, _books.GetAuthor(cy, _admin).BookCount);
        Assert.Null(_books.GetAuthor(cy, _limited));
        Assert.Null(_books.GetAuthor(ann, _none));

        Assert.Equal(new[] { "Fantasy 1", "Horror 2" }, Genres(_open));
        Assert.Equal(new[] { "Fantasy 1" }, Genres(_limited));
        Assert.Empty(Genres(_none));

        Assert.Equal(new[] { 1, 2 }, LibraryCounts(_admin));
        Assert.Equal(new[] { 1, 0 }, LibraryCounts(_limited));
        Assert.Equal(new[] { 0, 0 }, LibraryCounts(_none));
    }

    [Fact]
    public void SearchAndLiveHints_AreNarrowedTheSameWay()
    {
        SearchRepository search = new SearchRepository(_db.ConnectionManager);
        List<long> all = new List<long> { _one, _two, _three };

        Assert.Equal(new[] { _one, _two, _three }, search.VisibleBooks(all, _admin).OrderBy(id => id));
        Assert.Equal(new[] { _one, _two, _three }, search.VisibleBooks(all, _open).OrderBy(id => id));
        Assert.Equal(new[] { _one }, search.VisibleBooks(all, _limited));
        Assert.Empty(search.VisibleBooks(all, _none));
    }

    [Fact]
    public void ChangingTheSwitchOrTheTicks_ChangesWhatIsSeen_AtOnce()
    {
        UserRepository users = new UserRepository(_db.ConnectionManager);

        users.Update(_limited, "limited", UserRole.User, false, false, new List<long> { _second });
        Assert.Equal(new[] { "Three", "Two" }, Titles(_limited));

        users.Update(_limited, "limited", UserRole.User, false, true);
        Assert.Equal(new[] { "One", "Three", "Two" }, Titles(_limited));

        // An admin made a user: their own switch, which was off with nothing ticked, applies.
        users.Add(new UserData { Username = "another admin", PasswordHash = "h", Role = UserRole.Admin });
        users.Update(_admin, "admin", UserRole.User, false, false);
        Assert.Empty(Titles(_admin));

        new LibraryRepository(_db.ConnectionManager).Delete(_second);
        users.Update(_limited, "limited", UserRole.User, false, false);
        Assert.Empty(Titles(_limited));
    }

    [Fact]
    public void TheLibrariesThemselves_AreOnlyTheOnesAUserCanSee()
    {
        LibraryRepository libraries = new LibraryRepository(_db.ConnectionManager);

        Assert.Equal(new[] { "First", "Second" }, libraries.GetVisible(_admin).Select(l => l.Name));
        Assert.Equal(new[] { "First", "Second" }, libraries.GetVisible(_open).Select(l => l.Name));
        Assert.Equal(new[] { "First" }, libraries.GetVisible(_limited).Select(l => l.Name));
        Assert.Empty(libraries.GetVisible(_none));
        Assert.Empty(libraries.GetVisible(9999));

        Assert.Equal("Second", libraries.GetVisible(_second, _open).Name);
        Assert.Equal("First", libraries.GetVisible(_first, _limited).Name);
        Assert.Null(libraries.GetVisible(_second, _limited));
        Assert.Null(libraries.GetVisible(_first, _none));
        Assert.Null(libraries.GetVisible(9999, _admin));
    }

    // Reads that reach a book, an edition or a file by its id, without going through a list.
    [Fact]
    public void ByItsId_ABookInALibraryAUserCantSee_IsntThere()
    {
        long file = BookBrowseTests.FileOf(_db, _two);
        long edition = long.Parse(ImportRepositoryTests.Query(_db, $"SELECT id FROM edition WHERE book_id = {_two}"));
        // Its own KOReader hash: the test books otherwise all share one.
        const string md5 = "0123456789abcdef0123456789abcdef";
        using (Microsoft.Data.Sqlite.SqliteConnection connection = _db.ConnectionManager.CreateConnection())
        using (Microsoft.Data.Sqlite.SqliteCommand update = connection.CreateCommand())
        {
            update.CommandText = $"UPDATE stored_file SET koreader_md5 = '{md5}' WHERE id = (SELECT stored_file_id FROM file WHERE id = {file})";
            update.ExecuteNonQuery();
        }
        MetadataRepository metadata = new MetadataRepository(_db.ConnectionManager);
        ProgressRepository progress = new ProgressRepository(_db.ConnectionManager);
        KoSyncRepository koSync = new KoSyncRepository(_db.ConnectionManager);

        foreach (long hiddenFrom in new[] { _limited, _none, 9999 })
        {
            Assert.Null(_books.GetDownload(_two, file, hiddenFrom));
            Assert.Null(_books.GetComicFile(_two, file, hiddenFrom));
            Assert.Empty(_books.ListFileStates(new List<long> { file }, hiddenFrom));
            Assert.Empty(_books.ListSummaries(new List<long> { _two }, hiddenFrom));
            Assert.Empty(_books.GetVisibleIds(new[] { _two }, hiddenFrom));
            Assert.False(_books.ListEntries(new List<long> { _two }, hiddenFrom).TryGetValue(_two, out BookEntryData entry) && entry.Files.Count > 0);
            Assert.Null(metadata.GetVisible(_two, hiddenFrom));
            Assert.Null(progress.GetFile(_two, file, hiddenFrom));
            Assert.Null(progress.GetStartFile(_two, null, hiddenFrom));
            Assert.Null(progress.GetStartFile(_two, edition, hiddenFrom));
            Assert.Null(koSync.FindFile(md5, hiddenFrom));
        }

        foreach (long shownTo in new[] { _admin, _open })
        {
            Assert.NotNull(_books.GetDownload(_two, file, shownTo));
            Assert.Single(_books.ListFileStates(new List<long> { file }, shownTo));
            Assert.Single(_books.ListEntries(new List<long> { _two }, shownTo)[_two].Files);
            Assert.NotNull(metadata.GetVisible(_two, shownTo));
            Assert.NotNull(progress.GetFile(_two, file, shownTo));
            Assert.NotNull(progress.GetStartFile(_two, null, shownTo));
            Assert.NotNull(koSync.FindFile(md5, shownTo));
        }
    }

    // What a user read in a library they no longer see is kept, and not handed back.
    [Fact]
    public void ProgressInALibraryTheUserLost_IsKept_AndNotRead()
    {
        long file = BookBrowseTests.FileOf(_db, _two);
        long edition = long.Parse(ImportRepositoryTests.Query(_db, $"SELECT id FROM edition WHERE book_id = {_two}"));
        ProgressRepository progress = new ProgressRepository(_db.ConnectionManager);
        UserRepository users = new UserRepository(_db.ConnectionManager);
        progress.SavePosition(_open, _two, new PositionData { EditionId = edition, FileId = file, ResourceIndex = 0, Progression = 0.5, AnchorKind = AnchorKind.None, ReadAt = 10 });
        Assert.Single(progress.Get(_two, _open).Positions);

        users.Update(_open, "open", UserRole.User, false, false, new List<long> { _first });

        Assert.Empty(progress.Get(_two, _open).Positions);
        Assert.Equal("1", ImportRepositoryTests.Query(_db, $"SELECT COUNT(*) FROM progress WHERE user_id = {_open}"));

        users.Update(_open, "open", UserRole.User, false, true);
        Assert.Single(progress.Get(_two, _open).Positions);
    }

    private string[] Titles(long userId)
    {
        return _books.ListPage(new BookQuery { UserId = userId, Limit = 50 }).Books.Select(book => book.Title).ToArray();
    }

    private string[] Genres(long userId)
    {
        return _books.ListGroups(new BookQuery { UserId = userId, Group = BookGrouping.Genre }).Groups
            .Select(group => $"{group.Name} {group.Count}").ToArray();
    }

    private int[] LibraryCounts(long userId)
    {
        List<LibraryStatsData> stats = _books.GetLibraryStats(userId, 4);
        return new[] { _first, _second }.Select(library => stats.Find(s => s.LibraryId == library)?.BookCount ?? 0).ToArray();
    }
}

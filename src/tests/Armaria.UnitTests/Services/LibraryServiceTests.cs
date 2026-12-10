using System.Collections.Generic;
using Armaria.Server;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class LibraryServiceTests
{
    private readonly FakeLiveHints _hints = new FakeLiveHints();
    private readonly FakeLibraryRepository _repository = new FakeLibraryRepository();
    private readonly FakeFileSystem _fileSystem = new FakeFileSystem();
    private readonly FakeChangeMonitor _changes = new FakeChangeMonitor();
    private readonly LibraryService _service;

    public LibraryServiceTests()
    {
        _fileSystem.Directories.UnionWith(new[] { "/library/Books", "/library/Manga", "/library", "/library/Books/Fantasy", "/data/books" });
        _service = new LibraryService(_repository, _fileSystem, new ServerConfig { DataDirectory = "/data" }, _changes, _hints);
    }

    [Fact]
    public void ListLibraries_ReturnsTheLibrariesTheUserCanSee()
    {
        UserData reader = new UserData { Id = 7, Username = "reader" };
        _repository.Add(new LibraryData { Name = "Books", RootPath = "/books", Type = LibraryType.Books });
        long vault = _repository.Add(new LibraryData { Name = "Vault", RootPath = "/vault", Type = LibraryType.Books });
        _repository.Hidden.Add((reader.Id, vault));

        Assert.Equal("Books", Assert.Single(_service.ListLibraries(reader)).Name);
        Assert.Equal(2, _service.ListLibraries(new UserData { Id = 8, Username = "admin" }).Count);
    }

    [Fact]
    public void CreateLibrary_Valid_SavesTrimmedNameAndNormalizedRoot()
    {
        LibraryResult result = _service.CreateLibrary("  Books ", "/library/./Books/", LibraryType.Books);

        Assert.Equal(LibraryStatus.Success, result.Status);
        LibraryData saved = Assert.Single(_repository.Libraries);
        Assert.Equal("Books", saved.Name);
        Assert.Equal("/library/Books", saved.RootPath);
        Assert.Equal(LibraryType.Books, saved.Type);
        Assert.Same(saved, result.Library);
        Assert.Equal(1, _hints.LibraryHints);
    }

    [Fact]
    public void UpdateAndDelete_SendLibrariesHints_AFailedCreateDoesNot()
    {
        LibraryData library = _service.CreateLibrary("Books", "/library/Books", LibraryType.Books).Library;
        _service.CreateLibrary("Books", "/library/Other", LibraryType.Books);
        Assert.Equal(1, _hints.LibraryHints);

        _service.UpdateLibrary(library.Id, "Big Books", "/library/Books");
        _service.DeleteLibrary(library.Id);

        Assert.Equal(3, _hints.LibraryHints);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void CreateLibrary_BlankName_IsInvalid(string name)
    {
        Assert.Equal(LibraryStatus.InvalidName, _service.CreateLibrary(name, "/library/Books", LibraryType.Books).Status);
    }

    [Fact]
    public void CreateLibrary_NameTooLong_IsInvalid()
    {
        Assert.Equal(LibraryStatus.InvalidName,
            _service.CreateLibrary(new string('x', LibraryService.MaxNameLength + 1), "/library/Books", LibraryType.Books).Status);
    }

    [Fact]
    public void CreateLibrary_NameTakenIgnoringCase_IsConflict()
    {
        _service.CreateLibrary("Books", "/library/Books", LibraryType.Books);

        LibraryResult result = _service.CreateLibrary("BOOKS", "/library/Manga", LibraryType.Comics);

        Assert.Equal(LibraryStatus.NameTaken, result.Status);
        Assert.Single(_repository.Libraries);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("library/Books")]
    [InlineData("./Books")]
    public void CreateLibrary_RelativeOrMissingRoot_IsInvalid(string root)
    {
        Assert.Equal(LibraryStatus.InvalidRootPath, _service.CreateLibrary("Books", root, LibraryType.Books).Status);
    }

    [Fact]
    public void CreateLibrary_RootMissingOnDisk_IsNotFound()
    {
        Assert.Equal(LibraryStatus.RootNotFound, _service.CreateLibrary("Books", "/nowhere", LibraryType.Books).Status);
    }

    [Theory]
    [InlineData("/library/Books")]          // same folder
    [InlineData("/library/Books/Fantasy")]  // inside
    [InlineData("/library")]                // around
    public void CreateLibrary_OverlappingAnotherLibrary_IsConflict(string root)
    {
        _service.CreateLibrary("Books", "/library/Books", LibraryType.Books);

        Assert.Equal(LibraryStatus.RootOverlaps, _service.CreateLibrary("Other", root, LibraryType.Books).Status);
    }

    [Fact]
    public void CreateLibrary_SiblingWithSharedPrefix_IsFine()
    {
        _fileSystem.Directories.Add("/library/BooksExtra");
        _service.CreateLibrary("Books", "/library/Books", LibraryType.Books);

        Assert.Equal(LibraryStatus.Success, _service.CreateLibrary("Extra", "/library/BooksExtra", LibraryType.Books).Status);
    }

    [Theory]
    [InlineData("/data/books")]  // inside the data folder
    [InlineData("/")]            // around it
    public void CreateLibrary_OverlappingDataFolder_IsConflict(string root)
    {
        _fileSystem.Directories.Add("/");

        Assert.Equal(LibraryStatus.RootOverlaps, _service.CreateLibrary("Books", root, LibraryType.Books).Status);
    }

    [Fact]
    public void UpdateLibrary_Valid_ChangesNameAndRootButNotType()
    {
        long id = _service.CreateLibrary("Manga", "/library/Manga", LibraryType.Comics).Library.Id;

        LibraryResult result = _service.UpdateLibrary(id, "Comics", "/library/Books");

        Assert.Equal(LibraryStatus.Success, result.Status);
        LibraryData saved = _repository.Get(id);
        Assert.Equal("Comics", saved.Name);
        Assert.Equal("/library/Books", saved.RootPath);
        Assert.Equal(LibraryType.Comics, saved.Type);
    }

    [Fact]
    public void UpdateLibrary_KeepingItsOwnNameAndRoot_IsFine()
    {
        long id = _service.CreateLibrary("Books", "/library/Books", LibraryType.Books).Library.Id;

        Assert.Equal(LibraryStatus.Success, _service.UpdateLibrary(id, "books", "/library/Books/").Status);
    }

    [Fact]
    public void UpdateLibrary_IntoAnotherLibrarysRoot_IsConflict()
    {
        _service.CreateLibrary("Books", "/library/Books", LibraryType.Books);
        long id = _service.CreateLibrary("Manga", "/library/Manga", LibraryType.Comics).Library.Id;

        LibraryResult result = _service.UpdateLibrary(id, "Manga", "/library/Books/Fantasy");

        Assert.Equal(LibraryStatus.RootOverlaps, result.Status);
        Assert.Equal("/library/Manga", _repository.Get(id).RootPath);
    }

    [Fact]
    public void UpdateLibrary_Unknown_IsNotFound()
    {
        Assert.Equal(LibraryStatus.NotFound, _service.UpdateLibrary(99, "Books", "/library/Books").Status);
    }

    [Fact]
    public void DeleteLibrary_RemovesIt()
    {
        long id = _service.CreateLibrary("Books", "/library/Books", LibraryType.Books).Library.Id;

        Assert.True(_service.DeleteLibrary(id));
        Assert.False(_service.DeleteLibrary(id));
        Assert.Empty(_repository.Libraries);
    }

    [Theory]
    [InlineData("/a", "/a", true)]
    [InlineData("/a/b", "/a", true)]
    [InlineData("/a", "/a/b", true)]
    [InlineData("/a/b", "/a/c", false)]
    [InlineData("/ab", "/a", false)]
    [InlineData("/A", "/a", false)]
    public void Overlaps(string a, string b, bool expected)
    {
        Assert.Equal(expected, LibraryService.Overlaps(a, b));
    }

    [Fact]
    public void Create_RootChange_AndDelete_TellChangeDetection()
    {
        LibraryResult created = _service.CreateLibrary("Books", "/library/Books", LibraryType.Books);
        long id = created.Library.Id;
        _service.UpdateLibrary(id, "Novels", "/library/Books");
        _service.UpdateLibrary(id, "Novels", "/library/Manga");
        _service.DeleteLibrary(id);
        _service.DeleteLibrary(id);

        Assert.Equal(new[] { id, id }, _changes.Changed);
        Assert.Equal(new[] { id }, _changes.Removed);
    }

    [Fact]
    public void InvalidCreate_TellsNothing()
    {
        _service.CreateLibrary("Books", "/nowhere", LibraryType.Books);

        Assert.Empty(_changes.Changed);
    }

    [Fact]
    public void ListFolders_NoPath_StartsAtLibraryWithSortedVisibleFolders()
    {
        _fileSystem.Directories.UnionWith(new[] { "/library/.recycle", "/library/comics" });

        FolderListing listing = _service.ListFolders(null);

        Assert.Equal(FolderListStatus.Success, listing.Status);
        Assert.Equal("/library", listing.Path);
        Assert.Equal("/", listing.Parent);
        Assert.Equal(new List<string> { "Books", "comics", "Manga" }, listing.Folders);
    }

    [Fact]
    public void ListFolders_NoLibraryFolder_StartsAtTheRoot()
    {
        _fileSystem.Directories.Remove("/library");
        _fileSystem.Directories.RemoveWhere(d => d.StartsWith("/library/", System.StringComparison.Ordinal));
        _fileSystem.Directories.Add("/");

        FolderListing listing = _service.ListFolders("");

        Assert.Equal(FolderListStatus.Success, listing.Status);
        Assert.Equal("/", listing.Path);
        Assert.Null(listing.Parent);
        Assert.Equal(new List<string> { "data" }, listing.Folders);
    }

    [Fact]
    public void ListFolders_GivenPath_IsNormalized()
    {
        FolderListing listing = _service.ListFolders("/library/./Books/");

        Assert.Equal(FolderListStatus.Success, listing.Status);
        Assert.Equal("/library/Books", listing.Path);
        Assert.Equal("/library", listing.Parent);
        Assert.Equal(new List<string> { "Fantasy" }, listing.Folders);
    }

    [Theory]
    [InlineData("library/Books", FolderListStatus.InvalidPath)]
    [InlineData("/nowhere", FolderListStatus.NotFound)]
    public void ListFolders_BadPath_SaysWhy(string path, FolderListStatus expected)
    {
        Assert.Equal(expected, _service.ListFolders(path).Status);
    }

    [Fact]
    public void ListFolders_Unreadable_IsReportedNotEmpty()
    {
        _fileSystem.FailList = true;
        _fileSystem.FailListFolder = "/library/Books";

        FolderListing listing = _service.ListFolders("/library/Books");

        Assert.Equal(FolderListStatus.Unreadable, listing.Status);
        Assert.Empty(listing.Folders);
    }
}

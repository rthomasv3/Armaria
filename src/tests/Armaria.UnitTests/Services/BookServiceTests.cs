using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class BookServiceTests
{
    private readonly FakeBookRepository _books = new FakeBookRepository();
    private readonly FakeLibraryRepository _libraries = new FakeLibraryRepository();
    private readonly FakeFileSystem _files = new FakeFileSystem();
    private readonly BookService _service;
    private readonly UserData _user = new UserData { Id = 7, Username = "me", Role = UserRole.User };

    public BookServiceTests()
    {
        _service = new BookService(_books, _libraries, _files);
    }

    [Fact]
    public void ListBooks_AlwaysUsesTheSignedInUser_AndAnUnknownLibraryIsNull()
    {
        _libraries.Add(new LibraryData { Name = "Books", RootPath = "/b", Type = LibraryType.Books });

        Assert.NotNull(_service.ListBooks(new BookQuery { UserId = 1, LibraryId = 1 }, _user));
        Assert.Equal(7, _books.LastQuery.UserId);
        Assert.Null(_service.ListBooks(new BookQuery { LibraryId = 99 }, _user));
        Assert.NotNull(_service.ListGroups(new BookQuery { Group = BookGrouping.Author }, _user));
    }

    [Fact]
    public void GetFacets_UnknownLibraryIsNull()
    {
        _libraries.Add(new LibraryData { Name = "Books", RootPath = "/b", Type = LibraryType.Books });

        Assert.NotNull(_service.GetFacets(1, _user));
        Assert.Null(_service.GetFacets(99, _user));
    }

    [Fact]
    public void GetDownload_ResolvesInsideTheLibrary()
    {
        _books.Download = new DownloadFileData { LibraryRoot = "/library/Books", RelativePath = "Frank Herbert/Dune/Dune.epub", Format = FileFormat.Epub, Sha256 = "abc123" };
        _files.Files["/library/Books/Frank Herbert/Dune/Dune.epub"] = new byte[1];

        DownloadData file = _service.GetDownload(1, 2, _user);

        Assert.Equal("/library/Books/Frank Herbert/Dune/Dune.epub", file.FullPath);
        Assert.Equal("Dune.epub", file.FileName);
        Assert.Equal("application/epub+zip", file.ContentType);
        Assert.Equal("abc123", file.Sha256);
    }

    [Theory]
    [InlineData("../Other/secret.epub")]
    [InlineData("/etc/passwd")]
    [InlineData("a/../../Books2/x.epub")]
    public void GetDownload_NeverLeavesTheLibraryFolder(string relativePath)
    {
        _books.Download = new DownloadFileData { LibraryRoot = "/library/Books", RelativePath = relativePath, Format = FileFormat.Epub };
        foreach (string path in new[] { "/library/Other/secret.epub", "/etc/passwd", "/library/Books2/x.epub" })
        {
            _files.Files[path] = new byte[1];
        }

        Assert.Null(_service.GetDownload(1, 2, _user));
    }

    [Fact]
    public void GetDownload_GoneFromDisk_IsNull()
    {
        _books.Download = new DownloadFileData { LibraryRoot = "/library/Books", RelativePath = "Dune.epub", Format = FileFormat.Epub };

        Assert.Null(_service.GetDownload(1, 2, _user));
    }
}

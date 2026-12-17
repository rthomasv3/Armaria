using System.IO;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Armaria.UnitTests.Formats;
using Armaria.UnitTests.Imaging;
using SkiaSharp;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class ComicPageServiceTests
{
    private const string ComicPath = "/library/Comics/Berserk/Berserk v01.cbz";

    private readonly FakeBookRepository _books = new FakeBookRepository();
    private readonly FakeFileSystem _files = new FakeFileSystem();
    private readonly ComicPageService _service;
    private readonly UserData _user = new UserData { Id = 7, Username = "me", Role = UserRole.User };
    private readonly byte[] _page = TestImages.Encode(1000, 1500, SKColors.SteelBlue, SKEncodedImageFormat.Jpeg);

    public ComicPageServiceTests()
    {
        _service = new ComicPageService(_books, _files);
        _books.ComicFile = new ComicFileData
        {
            StoredFileId = 3,
            LibraryRoot = "/library/Comics",
            RelativePath = "Berserk/Berserk v01.cbz",
            Format = FileFormat.Cbz,
            Sha256 = "abc123",
            ReadingDirection = ReadingDirection.RightToLeft,
            EditionId = 9,
            PageCount = 2,
        };
        _books.ComicPages.Add(new ComicPageData { Index = 0, EntryName = "01.jpg", Width = 1000, Height = 1500 });
        _books.ComicPages.Add(new ComicPageData { Index = 1, EntryName = "02-03.jpg", Width = 2000, Height = 1500, DoublePage = true });
        using MemoryStream cbz = TestComics.Cbz(("01.jpg", _page), ("02-03.jpg", _page));
        _files.Files[ComicPath] = cbz.ToArray();
    }

    [Theory]
    [InlineData(1, 2000, 320)]
    [InlineData(320, 2000, 320)]
    [InlineData(321, 2000, 640)]
    [InlineData(1100, 2000, 1280)]
    [InlineData(1920, 2000, 1920)]
    public void SnapWidth_RoundsUpToAStep(int requested, int pageWidth, int expected)
    {
        Assert.Equal(expected, ComicPageService.SnapWidth(requested, pageWidth));
    }

    // A step at or above the page's own width, or past the last step: the original.
    [Theory]
    [InlineData(1100, 1280)]
    [InlineData(1100, 1200)]
    [InlineData(2561, 6000)]
    [InlineData(320, 300)]
    public void SnapWidth_NeverUpscales(int requested, int pageWidth)
    {
        Assert.Null(ComicPageService.SnapWidth(requested, pageWidth));
    }

    [Fact]
    public void ListPages_HasThePagesAndDirection()
    {
        ComicPagesData pages = _service.ListPages(1, 2, _user);

        Assert.Equal(ReadingDirection.RightToLeft, pages.ReadingDirection);
        Assert.Equal(2, pages.Pages.Count);
        Assert.True(pages.Pages[1].DoublePage);
    }

    // An EPUB in a Comics library: its pages are images inside it, read as a CBZ's are.
    [Fact]
    public void AComicEpub_HasPages_ReadFromInsideIt()
    {
        const string path = "/library/Comics/Berserk/Berserk v01.epub";
        _books.ComicFile.Format = FileFormat.Epub;
        _books.ComicFile.LibraryType = LibraryType.Comics;
        _books.ComicFile.RelativePath = "Berserk/Berserk v01.epub";
        _books.ComicPages[0].EntryName = "OEBPS/image/i-000.jpg";
        _files.Files[path] = TestComics.Epub(new[] { ("i-000.jpg", _page) }).ToArray();

        Assert.Equal(2, _service.ListPages(1, 2, _user).Pages.Count);
        ComicPageImage image = _service.ReadPage(_service.FindPage(1, 2, 0, null, _user));

        Assert.Equal("image/jpeg", image.ContentType);
        Assert.Equal(_page, image.Data);
    }

    [Fact]
    public void NotAComic_GoneFromDisk_OrOutsideTheLibrary_IsNotFound()
    {
        _books.ComicFile.Format = FileFormat.Pdf;
        Assert.Null(_service.ListPages(1, 2, _user));
        Assert.Null(_service.FindPage(1, 2, 0, null, _user));

        // An EPUB in a Books library is a book of chapters.
        _books.ComicFile.Format = FileFormat.Epub;
        _books.ComicFile.LibraryType = LibraryType.Books;
        Assert.Null(_service.ListPages(1, 2, _user));
        _books.ComicFile.LibraryType = LibraryType.Comics;

        _books.ComicFile.Format = FileFormat.Cbz;
        _books.ComicFile.RelativePath = "../Books/x.cbz";
        _files.Files["/library/Books/x.cbz"] = _files.Files[ComicPath];
        Assert.Null(_service.ListPages(1, 2, _user));

        _books.ComicFile.RelativePath = "Berserk/Berserk v02.cbz";
        Assert.Null(_service.FindPage(1, 2, 0, null, _user));

        _books.ComicFile = null;
        Assert.Null(_service.ListPages(1, 2, _user));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void FindPage_NoSuchPage_IsNull(int index)
    {
        Assert.Null(_service.FindPage(1, 2, index, null, _user));
    }

    [Fact]
    public void FindPage_TagsByHashPageAndStep()
    {
        ComicPageSource original = _service.FindPage(1, 2, 1, null, _user);
        ComicPageSource shrunk = _service.FindPage(1, 2, 1, 1100, _user);
        ComicPageSource tooWide = _service.FindPage(1, 2, 0, 1100, _user);

        Assert.Equal(ComicPath, original.FullPath);
        Assert.Equal("02-03.jpg", original.EntryName);
        Assert.Null(original.Width);
        Assert.Equal("\"abc123-1\"", original.ETag);
        Assert.Equal(1280, shrunk.Width);
        Assert.Equal("\"abc123-1-1280\"", shrunk.ETag);
        Assert.Null(tooWide.Width);
        Assert.Equal("\"abc123-0\"", tooWide.ETag);
    }

    [Fact]
    public void ReadPage_OriginalBytes_OrShrunkToWebP()
    {
        ComicPageImage original = _service.ReadPage(_service.FindPage(1, 2, 0, null, _user));
        ComicPageImage shrunk = _service.ReadPage(_service.FindPage(1, 2, 0, 320, _user));

        Assert.Equal(_page, original.Data);
        Assert.Equal("image/jpeg", original.ContentType);
        Assert.Equal("image/webp", shrunk.ContentType);
        using SKBitmap bitmap = TestImages.Decode(shrunk.Data);
        Assert.Equal(320, bitmap.Width);
    }

    // The file changed since the last scan and no longer has that entry.
    [Fact]
    public void ReadPage_EntryGone_IsNull()
    {
        ComicPageSource page = _service.FindPage(1, 2, 0, null, _user);
        using MemoryStream changed = TestComics.Cbz(("other.jpg", _page));
        _files.Files[ComicPath] = changed.ToArray();

        Assert.Null(_service.ReadPage(page));
    }

    // A page Skia can't decode (here a bare GIF header) may still show in the browser: sent as it is.
    [Fact]
    public void ReadPage_UndecodablePage_GoesOutAsItIs()
    {
        byte[] gif = TestComics.Gif(1000, 1500);
        using MemoryStream cbz = TestComics.Cbz(("01.jpg", gif));
        _files.Files[ComicPath] = cbz.ToArray();

        ComicPageImage image = _service.ReadPage(_service.FindPage(1, 2, 0, 320, _user));

        Assert.Equal(gif, image.Data);
        Assert.Equal("image/gif", image.ContentType);
    }

    // OPDS page streaming: JPEG, tagged apart from the app's WebP, with what recording the
    // reading needs.
    [Fact]
    public void FindPage_AsJpeg_IsTaggedApart()
    {
        ComicPageSource jpeg = _service.FindPage(1, 2, 1, 1100, _user, jpeg: true);
        ComicPageSource original = _service.FindPage(1, 2, 0, null, _user, jpeg: true);

        Assert.True(jpeg.Jpeg);
        Assert.Equal("\"abc123-1-1280-jpeg\"", jpeg.ETag);
        Assert.Equal("\"abc123-0-jpeg\"", original.ETag);
        Assert.Equal((9L, 1, 2), (jpeg.EditionId, jpeg.Index, jpeg.PageCount));
    }

    [Fact]
    public void ReadPage_AsJpeg_ShrinksToJpeg_AndSendsAJpegOriginalAsItIs()
    {
        ComicPageImage shrunk = _service.ReadPage(_service.FindPage(1, 2, 0, 320, _user, jpeg: true));
        ComicPageImage original = _service.ReadPage(_service.FindPage(1, 2, 0, null, _user, jpeg: true));

        Assert.Equal("image/jpeg", shrunk.ContentType);
        using (SKBitmap bitmap = TestImages.Decode(shrunk.Data))
        {
            Assert.Equal(320, bitmap.Width);
        }
        Assert.Equal(_page, original.Data);
    }

    // OPDS-PSE allows only JPEG, PNG and GIF: a WebP original is re-encoded at its own size.
    [Fact]
    public void ReadPage_AsJpeg_ReencodesAWebPOriginal()
    {
        byte[] webp = TestImages.Encode(1000, 1500, SKColors.SteelBlue, SKEncodedImageFormat.Webp);
        using MemoryStream cbz = TestComics.Cbz(("01.jpg", webp));
        _files.Files[ComicPath] = cbz.ToArray();

        ComicPageImage image = _service.ReadPage(_service.FindPage(1, 2, 0, null, _user, jpeg: true));

        Assert.Equal("image/jpeg", image.ContentType);
        using SKBitmap bitmap = TestImages.Decode(image.Data);
        Assert.Equal(1000, bitmap.Width);
    }
}

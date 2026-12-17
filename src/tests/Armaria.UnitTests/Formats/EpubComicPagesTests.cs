using System.Collections.Generic;
using System.IO;
using System.Linq;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats;
using Armaria.Server.Formats.Models;
using Xunit;

namespace Armaria.UnitTests.Formats;

// An EPUB in a Comics library: its pages are the images its spine shows.
public sealed class EpubComicPagesTests
{
    private const string BooksLibrary = " EPUB books belong in a Books library.";

    [Fact]
    public void Pages_FollowTheSpine_WithTheirSizes()
    {
        // Named so that the spine's order isn't the names' order.
        ReadResult result = ReadComic(TestComics.Epub(new[]
        {
            ("cover.jpg", TestComics.Jpeg(985, 1400)),
            ("i-010.png", TestComics.Png(1801, 2560)),
            ("i-002.webp", TestComics.WebPLossy(700, 1000)),
            ("i-001.gif", TestComics.Gif(640, 960)),
        }));

        Assert.Equal(ReadStatus.Read, result.Status);
        BookFileInfo info = result.Info;
        Assert.Equal(FileFormat.Epub, info.Format);
        Assert.Equal(4, info.PageCount);
        Assert.Equal(
            new[] { "OEBPS/image/cover.jpg", "OEBPS/image/i-010.png", "OEBPS/image/i-002.webp", "OEBPS/image/i-001.gif" },
            info.Resources.Select(r => r.EntryName));
        Assert.Equal(new[] { (985, 1400), (1801, 2560), (700, 1000), (640, 960) }, info.Resources.Select(r => (r.Width.Value, r.Height.Value)));
        Assert.Equal(Enumerable.Range(0, 4), info.Resources.Select(r => r.Index));
        Assert.All(info.Resources, r => Assert.Equal(1, r.SizeBytes));
        Assert.All(info.Resources, r => Assert.False(r.DoublePage));
    }

    [Fact]
    public void Metadata_IsTheEpubs_WithoutASeries()
    {
        ReadResult result = ReadComic(TestComics.Epub(
            new[] { ("i-000.jpg", TestComics.Jpeg(985, 1400)) },
            metadata: @"<dc:publisher>Tidewater</dc:publisher>
                <meta property=""belongs-to-collection"" id=""s"">Harbor Lights</meta>
                <meta refines=""#s"" property=""collection-type"">series</meta>
                <meta refines=""#s"" property=""group-position"">1</meta>"));

        BookFileInfo info = result.Info;
        Assert.Equal("Harbor Lights (Manga) Volume 1", info.Title);
        Assert.Equal("Tidewater", info.Publisher);
        Assert.Equal(("Mina Sato", "art"), (info.Contributors.Single().Name, info.Contributors.Single().Role));
        // A comic's series is its folder; its numbers are in its name.
        Assert.Empty(info.Series);
        Assert.Null(info.Comic);
    }

    [Theory]
    [InlineData(true, ReadingDirection.RightToLeft)]
    [InlineData(false, null)]
    public void ReadingDirection_IsTheSpines(bool rightToLeft, ReadingDirection? expected)
    {
        ReadResult result = ReadComic(TestComics.Epub(new[] { ("i-000.jpg", TestComics.Jpeg(985, 1400)) }, rightToLeft));

        Assert.Equal(expected, result.Info.ReadingDirection);
    }

    [Fact]
    public void APage_CanShowItsImageInAnImgElement_WithADescription()
    {
        ReadResult result = ReadComic(TestComics.Epub(
            new[] { ("a.jpg", TestComics.Jpeg(10, 20)), ("b.jpg", TestComics.Jpeg(30, 40)) },
            pages: new Dictionary<int, string>
            {
                [0] = TestComics.EpubPage(@"<div><img src=""../image/a.jpg"" alt=""Page one""/></div>"),
                [1] = TestComics.EpubPage(@"<svg xmlns=""http://www.w3.org/2000/svg""><title>Page two</title><desc>A harbor</desc><image href=""../image/b.jpg#frame""/></svg>"),
            }));

        Assert.Equal(ReadStatus.Read, result.Status);
        Assert.Equal(new[] { "OEBPS/image/a.jpg", "OEBPS/image/b.jpg" }, result.Info.Resources.Select(r => r.EntryName));
    }

    [Fact]
    public void ASpineItem_CanBeTheImageItself()
    {
        string opf = @"<?xml version=""1.0""?>
<package xmlns=""http://www.idpf.org/2007/opf"" version=""3.0"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/""><dc:title>Loose Pages</dc:title></metadata>
  <manifest>
    <item id=""a"" href=""a.png"" media-type=""image/png""/>
    <item id=""b"" href=""b.jpg"" media-type=""image/jpeg""/>
  </manifest>
  <spine><itemref idref=""b""/><itemref idref=""a""/></spine>
</package>";
        ReadResult result = ReadComic(TestBooks.Epub(opf: opf, files: new Dictionary<string, byte[]>
        {
            ["OEBPS/a.png"] = TestComics.Png(100, 200),
            ["OEBPS/b.jpg"] = TestComics.Jpeg(300, 400),
        }));

        Assert.Equal(ReadStatus.Read, result.Status);
        Assert.Equal(new[] { ("OEBPS/b.jpg", 300), ("OEBPS/a.png", 100) }, result.Info.Resources.Select(r => (r.EntryName, r.Width.Value)));
    }

    [Theory]
    [InlineData(@"<p>Chapter One</p>", "has no picture")]
    [InlineData(@"<img src=""../image/i-000.jpg""/><img src=""../image/i-001.jpg""/>", "has more than one picture")]
    [InlineData(@"<img src=""../image/i-001.jpg""/><p>Afterword</p>", "has text beside its picture")]
    [InlineData(@"<img src=""https://example.com/page.jpg""/>", "shows a picture that isn't a file in the EPUB")]
    [InlineData(@"<img src=""data:image/png;base64,AAAA""/>", "shows a picture that isn't a file in the EPUB")]
    public void APageThatIsntOnePicture_MakesItNotAComic(string body, string what)
    {
        ReadResult result = ReadComic(TestComics.Epub(
            new[] { ("i-000.jpg", TestComics.Jpeg(985, 1400)), ("i-001.jpg", TestComics.Jpeg(985, 1400)) },
            pages: new Dictionary<int, string> { [1] = TestComics.EpubPage(body) }));

        Assert.Equal(ReadStatus.Unsupported, result.Status);
        Assert.Equal($"Not a comic EPUB: the page 'OEBPS/xhtml/p1.xhtml' {what}.{BooksLibrary}", result.Problem);
    }

    [Fact]
    public void ABookOfText_IsNotAComic()
    {
        ReadResult result = ReadComic(TestBooks.Epub());

        Assert.Equal(ReadStatus.Unsupported, result.Status);
        Assert.Equal($"Not a comic EPUB: the page 'OEBPS/c1.xhtml' has no picture.{BooksLibrary}", result.Problem);
        Assert.Equal("Test Book", result.Info.Title);
    }

    [Fact]
    public void AnEpubWithNoPages_IsNotAComic()
    {
        string opf = TestBooks.MinimalOpf.Replace(@"<itemref idref=""c1""/>", "");

        ReadResult result = ReadComic(TestBooks.Epub(opf: opf));

        Assert.Equal(ReadStatus.Unsupported, result.Status);
        Assert.Equal($"Not a comic EPUB: it has no pages.{BooksLibrary}", result.Problem);
    }

    [Fact]
    public void PagesInAFormatWeCantShow_AreUnsupported()
    {
        ReadResult result = ReadComic(TestComics.Epub(new[] { ("i-000.jpg", TestComics.Jpeg(985, 1400)), ("i-001.avif", TestComics.Avif()) }));

        Assert.Equal(ReadStatus.Unsupported, result.Status);
        Assert.Equal("Pages in AVIF or HEIC aren't supported (OEBPS/image/i-001.avif).", result.Problem);
    }

    [Fact]
    public void APageShowingSomethingThatIsntAnImage_IsNotAComic()
    {
        ReadResult result = ReadComic(TestComics.Epub(new[] { ("i-000.svg", TestBooks.Utf8("<svg xmlns=\"http://www.w3.org/2000/svg\"/>")) }));

        Assert.Equal(ReadStatus.Unsupported, result.Status);
        Assert.Equal($"Not a comic EPUB: the page 'OEBPS/xhtml/p0.xhtml' doesn't show a JPEG, PNG, WebP or GIF picture.{BooksLibrary}", result.Problem);
    }

    [Fact]
    public void AMissingImageOrPage_IsBroken()
    {
        ReadResult noImage = ReadComic(TestComics.Epub(
            new[] { ("i-000.jpg", TestComics.Jpeg(985, 1400)) },
            pages: new Dictionary<int, string> { [0] = TestComics.EpubPage(TestComics.SvgImage("gone.jpg")) }));
        Assert.Equal(ReadStatus.Broken, noImage.Status);
        Assert.Equal("The page 'OEBPS/xhtml/p0.xhtml' shows a picture that isn't in the file ('OEBPS/image/gone.jpg').", noImage.Problem);

        string opf = TestBooks.MinimalOpf.Replace("c1.xhtml", "gone.xhtml");
        ReadResult noPage = ReadComic(TestBooks.Epub(opf: opf));
        Assert.Equal(ReadStatus.Broken, noPage.Status);
        Assert.Equal("Missing page 'OEBPS/gone.xhtml'.", noPage.Problem);
    }

    [Fact]
    public void AProtectedEpub_IsReportedAsProtected_WithoutItsPages()
    {
        MemoryStream epub = TestBooks.Epub(new Dictionary<string, string>
        {
            ["META-INF/encryption.xml"] = TestBooks.EncryptionXml("http://www.w3.org/2001/04/xmlenc#aes128-cbc"),
        });

        ReadResult result = ReadComic(epub);

        Assert.Equal(ReadStatus.Read, result.Status);
        Assert.Equal(FileProtection.Drm, result.Info.Protection);
        Assert.Empty(result.Info.Resources);
    }

    [Fact]
    public void InABooksLibrary_TheSameFileIsABookOfChapters()
    {
        MemoryStream epub = TestComics.Epub(new[] { ("i-000.jpg", TestComics.Jpeg(985, 1400)), ("i-001.jpg", TestComics.Jpeg(985, 1400)) });

        ReadResult result = BookFileReader.Read(epub, LibraryType.Books);

        Assert.Equal(ReadStatus.Read, result.Status);
        Assert.Equal(new[] { "OEBPS/xhtml/p0.xhtml", "OEBPS/xhtml/p1.xhtml" }, result.Info.Resources.Select(r => r.EntryName));
        Assert.All(result.Info.Resources, r => Assert.Null(r.Width));
        Assert.Null(result.Info.PageCount);
        Assert.Null(result.Info.ReadingDirection);
    }

    private static ReadResult ReadComic(Stream epub)
    {
        return BookFileReader.Read(epub, LibraryType.Comics);
    }
}

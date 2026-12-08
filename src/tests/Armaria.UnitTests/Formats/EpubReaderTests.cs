using System.Collections.Generic;
using System.IO;
using System.Linq;
using Armaria.Server.Formats;
using Armaria.Server.Formats.Epub;
using Armaria.Server.Formats.Models;
using Xunit;

namespace Armaria.UnitTests.Formats;

public sealed class EpubReaderTests
{
    [Fact]
    public void MinimalEpub_ReadsTitleAndSpine()
    {
        using MemoryStream epub = TestBooks.Epub();

        BookFileInfo info = EpubReader.Read(epub);

        Assert.Equal("Test Book", info.Title);
        Assert.Equal(FileProtection.None, info.Protection);
        ResourceInfo resource = Assert.Single(info.Resources);
        Assert.Equal("OEBPS/c1.xhtml", resource.EntryName);
        Assert.True(resource.SizeBytes > 0);
    }

    [Theory]
    [InlineData("http://www.w3.org/2001/04/xmlenc#aes128-cbc")]
    [InlineData("http://www.w3.org/2001/04/xmlenc#aes256-cbc")]
    public void EncryptedContent_IsDrm(string algorithm)
    {
        using MemoryStream epub = TestBooks.Epub(new Dictionary<string, string> { ["META-INF/encryption.xml"] = TestBooks.EncryptionXml(algorithm) });

        BookFileInfo info = EpubReader.Read(epub);

        Assert.Equal(FileProtection.Drm, info.Protection);
        Assert.Equal("Test Book", info.Title);
        Assert.Null(info.Cover);
    }

    [Theory]
    [InlineData("http://www.idpf.org/2008/embedding")]
    [InlineData("http://ns.adobe.com/pdf/enc#RC")]
    public void FontObfuscationOnly_IsNotDrm(string algorithm)
    {
        using MemoryStream epub = TestBooks.Epub(new Dictionary<string, string> { ["META-INF/encryption.xml"] = TestBooks.EncryptionXml(algorithm) });

        Assert.Equal(FileProtection.None, EpubReader.Read(epub).Protection);
    }

    [Theory]
    [InlineData("META-INF/rights.xml")]
    [InlineData("META-INF/sinf.xml")]
    public void AdobeOrAppleRightsFile_IsDrm(string entry)
    {
        using MemoryStream epub = TestBooks.Epub(new Dictionary<string, string> { [entry] = "<rights/>" });

        Assert.Equal(FileProtection.Drm, EpubReader.Read(epub).Protection);
    }

    [Fact]
    public void Epub3Metadata_RefinesCollectionsAndSubtitle()
    {
        string opf = @"<?xml version=""1.0""?>
<package xmlns=""http://www.idpf.org/2007/opf"" version=""3.0"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/"">
    <dc:title id=""t1"">The Way of Kings</dc:title>
    <dc:title id=""t2"">Book One</dc:title>
    <meta refines=""#t1"" property=""title-type"">main</meta>
    <meta refines=""#t2"" property=""title-type"">subtitle</meta>
    <dc:creator id=""a1"">Brandon Sanderson</dc:creator>
    <meta refines=""#a1"" property=""file-as"">Sanderson, Brandon</meta>
    <dc:contributor id=""a2"">Michael Whelan</dc:contributor>
    <meta refines=""#a2"" property=""role"" scheme=""marc:relators"">cov</meta>
    <meta property=""belongs-to-collection"" id=""c1"">The Stormlight Archive</meta>
    <meta refines=""#c1"" property=""collection-type"">series</meta>
    <meta refines=""#c1"" property=""group-position"">1</meta>
    <meta property=""belongs-to-collection"" id=""c2"">Editor's Picks</meta>
    <meta refines=""#c2"" property=""collection-type"">list</meta>
    <dc:identifier>urn:isbn:978-0-7653-2635-5</dc:identifier>
    <dc:description>&lt;p&gt;Roshar is a world &amp;amp; more.&lt;/p&gt;&lt;p&gt;Second.&lt;/p&gt;</dc:description>
  </metadata>
  <manifest/><spine/>
</package>";
        using MemoryStream epub = TestBooks.Epub(opf: opf);

        BookFileInfo info = EpubReader.Read(epub);

        Assert.Equal("The Way of Kings", info.Title);
        Assert.Equal("Book One", info.Subtitle);
        Assert.Equal("Sanderson, Brandon", info.Contributors[0].SortName);
        Assert.Equal("cov", info.Contributors[1].Role);
        SeriesInfo series = Assert.Single(info.Series);
        Assert.Equal("The Stormlight Archive", series.Name);
        Assert.Equal(1, series.Position);
        Assert.Equal("9780765326355", info.Isbn);
        Assert.Equal("Roshar is a world & more.\n\nSecond.", info.Description);
    }

    // What Calibre writes into EPUB 2 files: opf: attributes, its own meta tags, itself as a
    // "bkp" contributor, several dates and identifiers, and the cover by manifest id.
    [Fact]
    public void Epub2_CalibreMetadataAndCover()
    {
        string opf = @"<?xml version=""1.0""?>
<package xmlns=""http://www.idpf.org/2007/opf"" version=""2.0"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/"" xmlns:opf=""http://www.idpf.org/2007/opf"">
    <dc:title>The Valley of Fear</dc:title>
    <dc:creator opf:role=""aut"" opf:file-as=""Doyle, Arthur Conan"">Arthur Conan Doyle</dc:creator>
    <dc:contributor opf:role=""bkp"">calibre (7.0.0) [https://calibre-ebook.com]</dc:contributor>
    <dc:publisher>George H. Doran</dc:publisher>
    <dc:date opf:event=""modification"">2024-03-01</dc:date>
    <dc:date opf:event=""publication"">1915-02-27</dc:date>
    <dc:language>en</dc:language>
    <dc:identifier opf:scheme=""calibre"">5d3c5c1e-0000-4000-8000-000000000000</dc:identifier>
    <dc:identifier opf:scheme=""ISBN"">978-0-00-000001-9</dc:identifier>
    <dc:subject>Mystery</dc:subject>
    <dc:subject>Classics</dc:subject>
    <dc:subject>mystery</dc:subject>
    <dc:description>&lt;div&gt;&lt;p&gt;Holmes &lt;i&gt;and&lt;/i&gt; Watson.&lt;/p&gt;&lt;/div&gt;</dc:description>
    <meta name=""calibre:series"" content=""Sherlock Holmes""/>
    <meta name=""calibre:series_index"" content=""7.0""/>
    <meta name=""calibre:title_sort"" content=""Valley of Fear, The""/>
    <meta name=""cover"" content=""img-front""/>
  </metadata>
  <manifest>
    <item id=""c1"" href=""c1.xhtml"" media-type=""application/xhtml+xml""/>
    <item id=""img-front"" href=""images/front.jpg"" media-type=""image/jpeg""/>
    <item id=""img-cover-art"" href=""images/cover-art.png"" media-type=""image/png""/>
  </manifest>
  <spine><itemref idref=""c1""/></spine>
</package>";
        byte[] front = TestComics.Jpeg(600, 900);
        using MemoryStream epub = TestBooks.Epub(opf: opf, files: new Dictionary<string, byte[]>
        {
            ["OEBPS/images/front.jpg"] = front,
            ["OEBPS/images/cover-art.png"] = TestComics.Png(10, 10),
        });

        BookFileInfo info = EpubReader.Read(epub);

        Assert.Equal("The Valley of Fear", info.Title);
        Assert.Equal("Valley of Fear, The", info.SortTitle);
        Assert.Equal(
            new[] { ("Arthur Conan Doyle", "Doyle, Arthur Conan", "aut"), ("calibre (7.0.0) [https://calibre-ebook.com]", null, "bkp") },
            info.Contributors.Select(c => (c.Name, c.SortName, c.Role)));
        Assert.Equal("George H. Doran", info.Publisher);
        Assert.Equal(1915, info.PublishedYear);
        Assert.Equal("en", info.Language);
        Assert.Equal("9780000000019", info.Isbn);
        Assert.Equal(new[] { "Mystery", "Classics" }, info.Subjects);
        Assert.Equal("Holmes and Watson.", info.Description);
        SeriesInfo series = Assert.Single(info.Series);
        Assert.Equal(("Sherlock Holmes", 7.0), (series.Name, series.Position));
        Assert.Equal(front, info.Cover.Data);
        Assert.Equal("image/jpeg", info.Cover.MediaType);
    }

    [Theory]
    [InlineData(@"<dc:identifier opf:scheme=""ISBN"">978-0-00-000002-6</dc:identifier>", "9780000000026")]
    [InlineData("<dc:identifier>urn:isbn:9780000000033</dc:identifier>", "9780000000033")]
    // Unlabelled but valid, as Sigil writes it.
    [InlineData(@"<dc:identifier id=""uid"">978-0-00-000004-0</dc:identifier>", "9780000000040")]
    // A labelled ISBN wins over an unlabelled one before it.
    [InlineData(@"<dc:identifier>9780000000040</dc:identifier><dc:identifier opf:scheme=""isbn"">9780000000057</dc:identifier>", "9780000000057")]
    // Other schemes never count, even when the value looks like an ISBN.
    [InlineData(@"<dc:identifier opf:scheme=""URNISBN"">URNISBN/9780000000057</dc:identifier>", null)]
    [InlineData(@"<dc:identifier opf:scheme=""AMAZON"">0000000043</dc:identifier>", null)]
    [InlineData("<dc:identifier>urn:uuid:5d3c5c1e-0000-4000-8000-000000000000</dc:identifier>", null)]
    public void Isbn_OnlyFromIsbnIdentifiers(string identifiers, string expected)
    {
        string opf = $@"<?xml version=""1.0""?>
<package xmlns=""http://www.idpf.org/2007/opf"" version=""2.0"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/"" xmlns:opf=""http://www.idpf.org/2007/opf"">
    <dc:title>T</dc:title>{identifiers}
  </metadata>
  <manifest/><spine/>
</package>";
        using MemoryStream epub = TestBooks.Epub(opf: opf);

        Assert.Equal(expected, EpubReader.Read(epub).Isbn);
    }

    // As Standard Ebooks marks them: a real series, and reading lists typed "set".
    [Fact]
    public void Collections_OnlySeriesTypedOrUntypedAreSeries()
    {
        string opf = @"<?xml version=""1.0""?>
<package xmlns=""http://www.idpf.org/2007/opf"" version=""3.0"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/"">
    <dc:title>The Adventures of Sherlock Holmes</dc:title>
    <meta id=""collection-1"" property=""belongs-to-collection"">Sherlock Holmes</meta>
    <meta property=""collection-type"" refines=""#collection-1"">series</meta>
    <meta property=""group-position"" refines=""#collection-1"">3</meta>
    <meta id=""collection-2"" property=""belongs-to-collection"">Haycraft-Queen Cornerstones</meta>
    <meta property=""collection-type"" refines=""#collection-2"">set</meta>
    <meta id=""collection-3"" property=""belongs-to-collection"">Mystery Writers of America Top 100 Mysteries of All Time</meta>
    <meta property=""collection-type"" refines=""#collection-3"">set</meta>
    <meta property=""group-position"" refines=""#collection-3"">3</meta>
    <meta id=""collection-4"" property=""belongs-to-collection"">Untyped Series</meta>
  </metadata>
  <manifest/><spine/>
</package>";
        using MemoryStream epub = TestBooks.Epub(opf: opf);

        BookFileInfo info = EpubReader.Read(epub);

        Assert.Equal(new[] { "Sherlock Holmes|3", "Untyped Series|" }, info.Series.Select(s => s.Name + "|" + s.Position));
    }

    // A person with several roles gets them all, whatever their order: Standard Ebooks lists
    // the author's "ann" before "aut".
    [Fact]
    public void People_KeepEveryRole()
    {
        string opf = @"<?xml version=""1.0""?>
<package xmlns=""http://www.idpf.org/2007/opf"" version=""3.0"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/"">
    <dc:title>The Time Machine</dc:title>
    <dc:creator id=""author"">H. G. Wells</dc:creator>
    <meta property=""file-as"" refines=""#author"">Wells, H. G.</meta>
    <meta property=""role"" refines=""#author"" scheme=""marc:relators"">ann</meta>
    <meta property=""role"" refines=""#author"" scheme=""marc:relators"">aut</meta>
    <dc:contributor id=""producer-1"">Alex Cabal</dc:contributor>
    <meta property=""role"" refines=""#producer-1"" scheme=""marc:relators"">bkp</meta>
    <meta property=""role"" refines=""#producer-1"" scheme=""marc:relators"">pfr</meta>
    <dc:contributor id=""artist"">Paul Cézanne</dc:contributor>
    <meta property=""role"" refines=""#artist"" scheme=""marc:relators"">art</meta>
    <dc:contributor id=""no-role"">Someone</dc:contributor>
  </metadata>
  <manifest/><spine/>
</package>";
        using MemoryStream epub = TestBooks.Epub(opf: opf);

        BookFileInfo info = EpubReader.Read(epub);

        Assert.Equal(
            new[]
            {
                ("H. G. Wells", "Wells, H. G.", "ann"),
                ("H. G. Wells", "Wells, H. G.", "aut"),
                ("Alex Cabal", null, "bkp"),
                ("Alex Cabal", null, "pfr"),
                ("Paul Cézanne", null, "art"),
                ("Someone", null, "ctb"),
            },
            info.Contributors.Select(c => (c.Name, c.SortName, c.Role)));
    }

    // Each way a cover is found, in the order they're tried.
    [Theory]
    [InlineData(@"<item id=""a"" href=""art.png"" media-type=""image/png"" properties=""cover-image""/>", "", "OEBPS/art.png")]
    [InlineData(@"<item id=""page"" href=""text/cover.xhtml"" media-type=""application/xhtml+xml""/><item id=""a"" href=""images/art.png"" media-type=""image/png""/>",
        @"<guide><reference type=""cover"" href=""text/cover.xhtml#top""/></guide>", "OEBPS/images/art.png")]
    // Nothing points at it: a manifest image named like a cover.
    [InlineData(@"<item id=""i1"" href=""images/map.png"" media-type=""image/png""/><item id=""i2"" href=""images/Cover.png"" media-type=""image/png""/>", "", "OEBPS/images/Cover.png")]
    public void Cover_FoundEachWay(string manifestItems, string guide, string expectedEntry)
    {
        string opf = $@"<?xml version=""1.0""?>
<package xmlns=""http://www.idpf.org/2007/opf"" version=""3.0"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/""><dc:title>T</dc:title></metadata>
  <manifest>{manifestItems}</manifest>
  <spine/>
  {guide}
</package>";
        Dictionary<string, byte[]> files = new Dictionary<string, byte[]>
        {
            ["OEBPS/art.png"] = TestComics.Png(1, 1),
            ["OEBPS/images/art.png"] = TestComics.Png(2, 2),
            ["OEBPS/images/map.png"] = TestComics.Png(3, 3),
            ["OEBPS/images/Cover.png"] = TestComics.Png(4, 4),
            ["OEBPS/text/cover.xhtml"] = TestBooks.Utf8(@"<html xmlns=""http://www.w3.org/1999/xhtml""><body><div><img src=""../images/art.png"" alt=""""/></div></body></html>"),
        };
        using MemoryStream epub = TestBooks.Epub(opf: opf, files: files);

        BookFileInfo info = EpubReader.Read(epub);

        Assert.Equal(files[expectedEntry], info.Cover.Data);
    }

    // Calibre's split files can lack an extension (".html_split_000"): the spine still lists them.
    [Fact]
    public void ExtensionlessContentFiles_AreStillTheSpine()
    {
        string opf = @"<?xml version=""1.0""?>
<package xmlns=""http://www.idpf.org/2007/opf"" version=""2.0"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/""><dc:title>T</dc:title></metadata>
  <manifest>
    <item id=""t"" href=""titlepage.xhtml"" media-type=""application/xhtml+xml""/>
    <item id=""s0"" href="".html_split_000"" media-type=""application/xhtml+xml""/>
    <item id=""s1"" href="".html_split_001"" media-type=""application/xhtml+xml""/>
  </manifest>
  <spine><itemref idref=""t""/><itemref idref=""s0""/><itemref idref=""s1""/></spine>
</package>";
        string page = "<html xmlns=\"http://www.w3.org/1999/xhtml\"><body><p>Text</p></body></html>";
        using MemoryStream epub = TestBooks.Epub(new Dictionary<string, string>
        {
            ["OEBPS/titlepage.xhtml"] = page,
            ["OEBPS/.html_split_000"] = page,
            ["OEBPS/.html_split_001"] = page,
        }, opf);

        BookFileInfo info = EpubReader.Read(epub);

        Assert.Equal(new[] { "OEBPS/titlepage.xhtml", "OEBPS/.html_split_000", "OEBPS/.html_split_001" }, info.Resources.Select(r => r.EntryName));
        Assert.All(info.Resources, r => Assert.True(r.SizeBytes > 0, r.EntryName));
    }

    [Fact]
    public void MissingContainer_IsBroken()
    {
        using MemoryStream stream = new MemoryStream();
        using (System.IO.Compression.ZipArchive zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            zip.CreateEntry("mimetype");
        }
        stream.Position = 0;

        Assert.Throws<BookFormatException>(() => EpubReader.Read(stream));
    }

    [Fact]
    public void ExternalEntities_AreNotResolved()
    {
        string opf = @"<?xml version=""1.0""?>
<!DOCTYPE package [<!ENTITY xxe SYSTEM ""file:///etc/passwd"">]>
<package xmlns=""http://www.idpf.org/2007/opf"" version=""3.0"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/""><dc:title>A&xxe;B</dc:title></metadata>
  <manifest/><spine/>
</package>";
        using MemoryStream epub = TestBooks.Epub(opf: opf);

        // DTDs are ignored, so the entity is undefined: either a broken file or no file content leaks.
        try
        {
            BookFileInfo info = EpubReader.Read(epub);
            Assert.DoesNotContain("root:", info.Title ?? "");
        }
        catch (BookFormatException)
        {
        }
    }

    [Theory]
    [InlineData("OEBPS/", "Text/ch1.xhtml", "OEBPS/Text/ch1.xhtml")]
    [InlineData("OEBPS/Text/", "../Images/cover.jpg", "OEBPS/Images/cover.jpg")]
    [InlineData("", "./a%20b.html", "a b.html")]
    [InlineData("OEBPS/", "../../escape.jpg", "escape.jpg")]
    public void ResolvePath(string folder, string href, string expected)
    {
        Assert.Equal(expected, EpubReader.ResolvePath(folder, href));
    }
}

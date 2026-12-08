using System;
using System.IO;
using System.Linq;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats;
using Armaria.Server.Formats.Cbz;
using Armaria.Server.Formats.Models;
using Xunit;

namespace Armaria.UnitTests.Formats;

public sealed class CbzReaderTests
{
    [Fact]
    public void Pages_InEveryFormat_WithTheirSizes()
    {
        BookFileInfo info = Read(
            ("01.jpg", TestComics.Jpeg(1131, 1600)),
            ("02.png", TestComics.Png(800, 1200)),
            ("03.gif", TestComics.Gif(640, 960)),
            ("04.webp", TestComics.WebPLossy(700, 1000)),
            ("05.webp", TestComics.WebPLossless(701, 1001)),
            ("06.webp", TestComics.WebPExtended(2262, 1600)));

        Assert.Equal(FileFormat.Cbz, info.Format);
        Assert.Equal(FileProtection.None, info.Protection);
        Assert.Equal(6, info.PageCount);
        Assert.Equal(
            new[] { (1131, 1600), (800, 1200), (640, 960), (700, 1000), (701, 1001), (2262, 1600) },
            info.Resources.Select(r => (r.Width.Value, r.Height.Value)));
        Assert.Equal(Enumerable.Range(0, 6), info.Resources.Select(r => r.Index));
        Assert.All(info.Resources, r => Assert.Equal(1, r.SizeBytes));
        Assert.All(info.Resources, r => Assert.False(r.DoublePage));
        Assert.Null(info.Comic);
        Assert.Null(info.ReadingDirection);
    }

    [Fact]
    public void JpegSize_AfterALargeExifBlock()
    {
        BookFileInfo info = Read(("p.jpg", TestComics.Jpeg(1500, 2200, padding: 200_000)));

        Assert.Equal((1500, 2200), (info.Resources[0].Width.Value, info.Resources[0].Height.Value));
    }

    [Fact]
    public void PagesAreRecognizedByContent_NotByName()
    {
        BookFileInfo info = Read(
            ("page-one", TestComics.Png(10, 20)),
            ("page-two.txt", TestComics.Jpeg(30, 40)));

        Assert.Equal(new[] { "page-one", "page-two.txt" }, info.Resources.Select(r => r.EntryName));
    }

    [Fact]
    public void Pages_SortNaturally_ByFullPath()
    {
        BookFileInfo info = Read(
            ("p10.jpg", TestComics.Jpeg(1, 1)),
            ("p001.jpg", TestComics.Jpeg(1, 1)),
            ("p000x2.jpg", TestComics.Jpeg(1, 1)),
            ("p2.jpg", TestComics.Jpeg(1, 1)),
            ("p000.jpg", TestComics.Jpeg(1, 1)),
            ("p000x1.png", TestComics.Png(1, 1)),
            ("Chapter 10/01.jpg", TestComics.Jpeg(1, 1)),
            ("Chapter 9/01.jpg", TestComics.Jpeg(1, 1)));

        Assert.Equal(
            new[] { "Chapter 9/01.jpg", "Chapter 10/01.jpg", "p000.jpg", "p000x1.png", "p000x2.jpg", "p001.jpg", "p2.jpg", "p10.jpg" },
            info.Resources.Select(r => r.EntryName));
    }

    [Fact]
    public void NonImagesHiddenFilesAndMacFolders_AreIgnored()
    {
        BookFileInfo info = Read(
            TestComics.Text("ComicInfo.xml", TestComics.ComicInfo("<Title>T</Title>")),
            TestComics.Text("readme.txt", "Scanned by someone"),
            TestComics.Text("info.nfo", "nfo"),
            ("Thumbs.db", new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }),
            ("__MACOSX/._01.jpg", TestComics.Jpeg(5, 5)),
            (".hidden.jpg", TestComics.Jpeg(5, 5)),
            ("extras/.DS_Store", TestComics.Jpeg(5, 5)),
            ("01.jpg", TestComics.Jpeg(100, 150)));

        Assert.Equal("01.jpg", Assert.Single(info.Resources).EntryName);
    }

    [Theory]
    [InlineData("AVIF or HEIC")]
    [InlineData("JPEG XL")]
    public void OtherImageFormats_MakeTheWholeFileUnsupported(string format)
    {
        byte[] other = format == "JPEG XL" ? TestComics.JpegXl() : TestComics.Avif();
        using MemoryStream cbz = TestComics.Cbz(("01.jpg", TestComics.Jpeg(1, 1)), ("02.img", other), ("03.jpg", TestComics.Jpeg(1, 1)));

        ReadResult result = BookFileReader.Read(cbz);

        Assert.Equal(ReadStatus.Unsupported, result.Status);
        Assert.Equal($"Pages in {format} aren't supported (02.img).", result.Problem);
    }

    [Fact]
    public void ZipWithNoPages_IsUnsupported()
    {
        using MemoryStream cbz = TestComics.Cbz(TestComics.Text("ComicInfo.xml", TestComics.ComicInfo("")), TestComics.Text("a.txt", "x"));

        ReadResult result = BookFileReader.Read(cbz);

        Assert.Equal(ReadStatus.Unsupported, result.Status);
        Assert.NotNull(result.Problem);
    }

    [Fact]
    public void PageWithACutOffHeader_IsBroken()
    {
        byte[] jpeg = TestComics.Jpeg(100, 100, padding: 1000);
        using MemoryStream cbz = TestComics.Cbz(("01.jpg", jpeg[..600]));

        ReadResult result = BookFileReader.Read(cbz);

        Assert.Equal(ReadStatus.Broken, result.Status);
        Assert.Contains("01.jpg", result.Problem);
    }

    [Fact]
    public void ComicInfo_Metadata()
    {
        string comicInfo = TestComics.ComicInfo(@"
  <Title>The Black Swordsman</Title>
  <Series>Berserk</Series>
  <Number>3</Number>
  <Volume>1</Volume>
  <AlternateSeries>Golden Age, Dark Horse Deluxe</AlternateSeries>
  <AlternateNumber>2.5</AlternateNumber>
  <Summary>&lt;p&gt;Guts, the &lt;b&gt;Black&lt;/b&gt; Swordsman.&lt;/p&gt;&lt;p&gt;Second.&lt;/p&gt;</Summary>
  <Year>2003</Year>
  <Writer>Kentaro Miura</Writer>
  <Penciller>Kentaro Miura, Studio Gaga</Penciller>
  <Inker>Studio Gaga</Inker>
  <Colorist> </Colorist>
  <Letterer>Dan Jackson</Letterer>
  <CoverArtist>Kentaro Miura</CoverArtist>
  <Editor>Chris Warner</Editor>
  <Translator>Jason DeAngelis</Translator>
  <Publisher>Dark Horse</Publisher>
  <Genre>Fantasy, Horror</Genre>
  <Tags>Dark Fantasy, Mercenaries</Tags>
  <LanguageISO>en</LanguageISO>
  <Manga>YesAndRightToLeft</Manga>");

        BookFileInfo info = Read(TestComics.Text("ComicInfo.xml", comicInfo), ("01.jpg", TestComics.Jpeg(1, 1)));

        Assert.Equal("The Black Swordsman", info.Title);
        Assert.Equal("Guts, the Black Swordsman.\n\nSecond.", info.Description);
        Assert.Equal(2003, info.PublishedYear);
        Assert.Equal("Dark Horse", info.Publisher);
        Assert.Equal("en", info.Language);
        Assert.Equal(ReadingDirection.RightToLeft, info.ReadingDirection);
        Assert.Equal("Berserk", info.Comic.Series);
        Assert.Equal("1", info.Comic.Volume);
        Assert.Equal("3", info.Comic.Number);
        Assert.Equal(
            new[]
            {
                "Kentaro Miura|aut", "Kentaro Miura|pnc", "Studio Gaga|pnc", "Studio Gaga|ink", "Dan Jackson|ltr",
                "Kentaro Miura|cov", "Chris Warner|edt", "Jason DeAngelis|trl",
            },
            info.Contributors.Select(c => c.Name + "|" + c.Role));
        Assert.Equal(new[] { "Fantasy", "Horror", "Dark Fantasy", "Mercenaries" }, info.Subjects);
        // The main series comes from the folder; only alternate series are series entries.
        Assert.Equal(new[] { "Golden Age|2.5", "Dark Horse Deluxe|" }, info.Series.Select(s => s.Name + "|" + s.Position));
    }

    [Theory]
    [InlineData("Yes")]
    [InlineData("No")]
    [InlineData("Unknown")]
    public void OnlyYesAndRightToLeft_SetsADirection(string manga)
    {
        BookFileInfo info = Read(
            TestComics.Text("ComicInfo.xml", TestComics.ComicInfo($"<Manga>{manga}</Manga>")),
            ("01.jpg", TestComics.Jpeg(1, 1)));

        Assert.Null(info.ReadingDirection);
    }

    [Fact]
    public void ComicInfoPages_DoublePagesAndFrontCover()
    {
        string comicInfo = TestComics.ComicInfo("<Series>S</Series>", @"
  <Page Image=""0"" Type=""InnerCover"" />
  <Page Image=""1"" Type=""FrontCover Story"" />
  <Page Image=""2"" DoublePage=""True"" />
  <Page Image=""3"" DoublePage=""false"" />
  <Page Image=""9"" DoublePage=""True"" Type=""FrontCover"" />");
        byte[] cover = TestComics.Png(300, 450);

        BookFileInfo info = Read(
            TestComics.Text("ComicInfo.xml", comicInfo),
            ("00.jpg", TestComics.Jpeg(1, 1)),
            ("01.png", cover),
            ("02.jpg", TestComics.Jpeg(2, 1)),
            ("03.jpg", TestComics.Jpeg(1, 1)));

        Assert.Equal(new[] { false, false, true, false }, info.Resources.Select(r => r.DoublePage));
        Assert.Equal(cover, info.Cover.Data);
    }

    [Fact]
    public void Cover_IsTheFirstPageWithoutAFrontCover()
    {
        byte[] first = TestComics.Jpeg(10, 15);

        BookFileInfo info = Read(("b.jpg", TestComics.Jpeg(20, 30)), ("a.jpg", first));

        Assert.Equal(first, info.Cover.Data);
    }

    [Fact]
    public void FrontCoverPastTheLastPage_FallsBackToTheFirst()
    {
        byte[] first = TestComics.Jpeg(10, 15);
        string comicInfo = TestComics.ComicInfo("", @"<Page Image=""5"" Type=""FrontCover"" />");

        BookFileInfo info = Read(TestComics.Text("ComicInfo.xml", comicInfo), ("a.jpg", first), ("b.jpg", TestComics.Jpeg(20, 30)));

        Assert.Equal(first, info.Cover.Data);
    }

    [Fact]
    public void BrokenComicInfo_IsIgnored_ThePagesStillRead()
    {
        BookFileInfo info = Read(TestComics.Text("ComicInfo.xml", "<ComicInfo><Title>Oops</ComicInfo>"), ("01.jpg", TestComics.Jpeg(1, 1)));

        Assert.Null(info.Title);
        Assert.Null(info.Comic);
        Assert.Single(info.Resources);
    }

    [Fact]
    public void ComicInfoWithADtd_IsReadWithoutResolvingIt()
    {
        string xml = @"<?xml version=""1.0""?>
<!DOCTYPE ComicInfo [ <!ENTITY secret SYSTEM ""file:///etc/passwd""> ]>
<ComicInfo><Title>Safe</Title><Summary>&secret;</Summary></ComicInfo>";

        BookFileInfo info = Read(TestComics.Text("ComicInfo.xml", xml), ("01.jpg", TestComics.Jpeg(1, 1)));

        Assert.Null(info.Description);
    }

    [Fact]
    public void ComicInfo_OtherRootElement_IsIgnored()
    {
        BookFileInfo info = Read(TestComics.Text("ComicInfo.xml", "<Other><Title>T</Title></Other>"), ("01.jpg", TestComics.Jpeg(1, 1)));

        Assert.Null(info.Title);
        Assert.Null(info.Comic);
    }

    [Fact]
    public void EncryptedPageEntry_IsPasswordProtected()
    {
        using MemoryStream cbz = TestComics.Cbz(("01.jpg", TestComics.Jpeg(1, 1)), ("02.jpg", TestComics.Jpeg(1, 1)));
        byte[] bytes = cbz.ToArray();
        // Set the "encrypted" bit (bit 0 of the general purpose flags) on 02.jpg's local and
        // central directory headers, as a zip tool with a password would.
        MarkEncrypted(bytes, "02.jpg");

        ReadResult result = BookFileReader.Read(new MemoryStream(bytes));

        Assert.Equal(ReadStatus.Read, result.Status);
        Assert.Equal(FileFormat.Cbz, result.Info.Format);
        Assert.Equal(FileProtection.Password, result.Info.Protection);
        Assert.Empty(result.Info.Resources);
    }

    [Fact]
    public void Epub_IsStillAnEpub()
    {
        using MemoryStream epub = TestBooks.Epub();

        Assert.Equal(FileFormat.Epub, BookFileReader.Read(epub).Info.Format);
    }

    [Fact]
    public void ReadEntry_ReturnsThatEntrysBytes()
    {
        byte[] page = TestComics.Jpeg(10, 20);
        using MemoryStream cbz = TestComics.Cbz(("Ch 1/01.jpg", TestComics.Jpeg(1, 1)), ("Ch 1/02.jpg", page));

        Assert.Equal(page, CbzReader.ReadEntry(cbz, "Ch 1/02.jpg", 1024));
    }

    // Read records names with "/" whatever the zip used.
    [Fact]
    public void ReadEntry_FindsABackslashNamedEntry()
    {
        byte[] page = TestComics.Png(10, 20);
        using MemoryStream cbz = TestComics.Cbz(("Ch 1\\01.png", page));

        Assert.Equal(page, CbzReader.ReadEntry(cbz, "Ch 1/01.png", 1024));
    }

    [Fact]
    public void ReadEntry_MissingTooLargeOrEncrypted_IsNull()
    {
        using MemoryStream cbz = TestComics.Cbz(("01.jpg", TestComics.Jpeg(1, 1, padding: 5000)), ("02.jpg", TestComics.Jpeg(1, 1)));
        byte[] encrypted = cbz.ToArray();
        MarkEncrypted(encrypted, "02.jpg");

        Assert.Null(CbzReader.ReadEntry(cbz, "03.jpg", 100_000));
        Assert.Null(CbzReader.ReadEntry(cbz, "01.jpg", 1000));
        Assert.Null(CbzReader.ReadEntry(new MemoryStream(encrypted), "02.jpg", 100_000));
        Assert.Null(CbzReader.ReadEntry(new MemoryStream(new byte[] { 1, 2, 3 }), "01.jpg", 100_000));
    }

    // Local file headers (PK\3\4) keep the flags at offset 6 and the name at 30; central
    // directory headers (PK\1\2) at 8 and 46.
    private static void MarkEncrypted(byte[] zip, string name)
    {
        byte[] nameBytes = System.Text.Encoding.UTF8.GetBytes(name);
        for (int i = 0; i + 46 + nameBytes.Length <= zip.Length; i++)
        {
            bool local = zip[i] == 'P' && zip[i + 1] == 'K' && zip[i + 2] == 3 && zip[i + 3] == 4;
            bool central = zip[i] == 'P' && zip[i + 1] == 'K' && zip[i + 2] == 1 && zip[i + 3] == 2;
            int nameOffset = local ? 30 : 46;
            if ((local || central) && zip.AsSpan(i + nameOffset, nameBytes.Length).SequenceEqual(nameBytes))
            {
                zip[i + (local ? 6 : 8)] |= 1;
            }
        }
    }

    private static BookFileInfo Read(params (string Name, byte[] Data)[] entries)
    {
        using MemoryStream cbz = TestComics.Cbz(entries);
        ReadResult result = BookFileReader.Read(cbz);
        Assert.Equal(ReadStatus.Read, result.Status);
        return result.Info;
    }
}

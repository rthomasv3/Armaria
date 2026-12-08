using System.Collections.Generic;
using System.IO;
using System.Linq;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats;
using Armaria.Server.Formats.Mobi;
using Armaria.Server.Formats.Models;
using Xunit;

namespace Armaria.UnitTests.Formats;

public sealed class MobiReaderTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void EncryptionFlag_IsDrm_ButTitleStillRead(int encryption)
    {
        using MemoryStream mobi = TestBooks.Mobi(encryption, 6, "Locked Book", new Dictionary<int, byte[]>());

        BookFileInfo info = MobiReader.Read(mobi);

        Assert.Equal(FileProtection.Drm, info.Protection);
        Assert.Equal("Locked Book", info.Title);
        Assert.Null(info.Cover);
    }

    [Fact]
    public void Exth_TitleAuthorsAndContributors()
    {
        using MemoryStream mobi = TestBooks.Mobi(0, 6, "Full Name", new Dictionary<int, byte[]>
        {
            [503] = TestBooks.Utf8("Updated Title"),
            [100] = TestBooks.Utf8("Fritz Leiber"),
            [108] = TestBooks.Utf8("calibre (2.6.0) [http://calibre-ebook.com]"),
            [104] = TestBooks.Utf8("978-0-441-79159-0"),
        });

        BookFileInfo info = MobiReader.Read(mobi);

        Assert.Equal(FileFormat.Mobi, info.Format);
        Assert.Equal("Updated Title", info.Title);
        Assert.Equal(
            new[] { ("Fritz Leiber", "aut"), ("calibre (2.6.0) [http://calibre-ebook.com]", "ctb") },
            info.Contributors.Select(c => (c.Name, c.Role)));
        Assert.Equal("9780441791590", info.Isbn);
    }

    [Fact]
    public void Exth_FullMetadata()
    {
        using MemoryStream mobi = TestBooks.Mobi(0, 6, "Full Name", new Dictionary<int, byte[]>
        {
            [100] = TestBooks.Utf8("Arthur Conan Doyle"),
            [101] = TestBooks.Utf8("George H. Doran"),
            [103] = TestBooks.Utf8("<p>Holmes <i>and</i> Watson.</p>"),
            [104] = TestBooks.Utf8("9780000000019"),
            [105] = TestBooks.Utf8("Mystery"),
            [106] = TestBooks.Utf8("1915-02-27"),
            [524] = TestBooks.Utf8("en"),
        });

        BookFileInfo info = MobiReader.Read(mobi);

        Assert.Equal("Full Name", info.Title);
        Assert.Equal(("Arthur Conan Doyle", "aut"), (info.Contributors[0].Name, info.Contributors[0].Role));
        Assert.Equal("George H. Doran", info.Publisher);
        Assert.Equal("Holmes and Watson.", info.Description);
        Assert.Equal("9780000000019", info.Isbn);
        Assert.Equal(new[] { "Mystery" }, info.Subjects);
        Assert.Equal(1915, info.PublishedYear);
        Assert.Equal("en", info.Language);
        // MOBI sections are reported by the client on first open, not read here.
        Assert.Empty(info.Resources);
    }

    // The cover is the first image record plus EXTH 201, which can point well past the first
    // image; without 201, the thumbnail's 202.
    [Theory]
    [InlineData(201, 2)]
    [InlineData(202, 1)]
    public void Cover_IsTheImageRecordExthPointsAt(int exthType, int offset)
    {
        byte[][] images = { TestComics.Png(1, 1), TestComics.Jpeg(2, 2), TestComics.Jpeg(600, 900) };
        using MemoryStream mobi = TestBooks.Mobi(0, 8, "KF8", new Dictionary<int, byte[]> { [exthType] = new byte[] { 0, 0, 0, (byte)offset } },
            images: images);

        BookFileInfo info = MobiReader.Read(mobi);

        Assert.Equal(images[offset], info.Cover.Data);
        Assert.Equal("image/jpeg", info.Cover.MediaType);
    }

    [Fact]
    public void CoverOffsetPastTheLastRecord_IsNoCover()
    {
        using MemoryStream mobi = TestBooks.Mobi(0, 6, "x", new Dictionary<int, byte[]> { [201] = new byte[] { 0, 0, 0, 5 } },
            images: new[] { TestComics.Jpeg(1, 1) });

        Assert.Null(MobiReader.Read(mobi).Cover);
    }

    [Fact]
    public void Version8_IsAzw3()
    {
        using MemoryStream mobi = TestBooks.Mobi(0, 8, "KF8", new Dictionary<int, byte[]>());

        Assert.Equal(FileFormat.Azw3, MobiReader.Read(mobi).Format);
    }

    [Fact]
    public void ComboFileWithKf8Boundary_IsAzw3()
    {
        using MemoryStream mobi = TestBooks.Mobi(0, 6, "Combo", new Dictionary<int, byte[]> { [121] = new byte[] { 0, 0, 0, 5 } });

        Assert.Equal(FileFormat.Azw3, MobiReader.Read(mobi).Format);
    }

    [Fact]
    public void Windows1252Title_IsDecoded()
    {
        // 0x93/0x94 are curly quotes in Windows-1252 but control characters in Latin-1.
        using MemoryStream mobi = TestBooks.Mobi(0, 6, "\u0093Quoted\u0094 Café", new Dictionary<int, byte[]>(), codePage: 1252);

        Assert.Equal("“Quoted” Café", MobiReader.Read(mobi).Title);
    }

    [Fact]
    public void Truncated_IsBroken()
    {
        using MemoryStream mobi = TestBooks.Mobi(0, 6, "x", new Dictionary<int, byte[]>());
        mobi.SetLength(100);

        Assert.Throws<BookFormatException>(() => MobiReader.Read(mobi));
    }
}

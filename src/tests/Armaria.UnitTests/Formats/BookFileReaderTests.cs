using System.Collections.Generic;
using System.IO;
using System.Text;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats;
using Armaria.Server.Formats.Models;
using Xunit;

namespace Armaria.UnitTests.Formats;

public sealed class BookFileReaderTests
{
    [Fact]
    public void Epub_DetectedByContent()
    {
        using MemoryStream epub = TestBooks.Epub();

        ReadResult result = BookFileReader.Read(epub);

        Assert.Equal(ReadStatus.Read, result.Status);
        Assert.Equal(FileFormat.Epub, result.Info.Format);
    }

    [Fact]
    public void Mobi_DetectedByContent()
    {
        using MemoryStream mobi = TestBooks.Mobi(0, 6, "x", new Dictionary<int, byte[]>());

        Assert.Equal(FileFormat.Mobi, BookFileReader.Read(mobi).Info.Format);
    }

    public static TheoryData<string, byte[], FileFormat> OtherFormats => new TheoryData<string, byte[], FileFormat>
    {
        { "KF8", TestBooks.Mobi(0, 8, "x", new Dictionary<int, byte[]>()).ToArray(), FileFormat.Azw3 },
        { "PDF", TestPdfs.Pdf(2, "x"), FileFormat.Pdf },
        { "PDF with object streams", TestPdfs.WithObjectStreams(2, "x"), FileFormat.Pdf },
        { "CBZ", TestComics.Cbz(("01.jpg", TestComics.Jpeg(10, 10))).ToArray(), FileFormat.Cbz },
    };

    [Theory]
    [MemberData(nameof(OtherFormats))]
    public void OtherFormats_DetectedByContent(string kind, byte[] content, FileFormat format)
    {
        ReadResult result = BookFileReader.Read(new MemoryStream(content));

        Assert.True(result.Status == ReadStatus.Read, kind);
        Assert.Equal(format, result.Info.Format);
    }

    [Theory]
    [InlineData("just some text")]
    [InlineData("")]
    [InlineData("TPZ0 topaz")]
    public void OtherContent_IsUnsupported(string content)
    {
        using MemoryStream stream = new MemoryStream(Encoding.ASCII.GetBytes(content));

        ReadResult result = BookFileReader.Read(stream);

        Assert.Equal(ReadStatus.Unsupported, result.Status);
        Assert.NotNull(result.Problem);
    }

    [Fact]
    public void ZipThatIsntAnEpub_IsUnsupported()
    {
        using MemoryStream stream = new MemoryStream();
        using (System.IO.Compression.ZipArchive zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            zip.CreateEntry("001.jpg");
        }
        stream.Position = 0;

        Assert.Equal(ReadStatus.Unsupported, BookFileReader.Read(stream).Status);
    }

    [Fact]
    public void BrokenMobi_IsBroken()
    {
        using MemoryStream mobi = TestBooks.Mobi(0, 6, "x", new Dictionary<int, byte[]>());
        mobi.SetLength(100);

        ReadResult result = BookFileReader.Read(mobi);

        Assert.Equal(ReadStatus.Broken, result.Status);
        Assert.NotNull(result.Problem);
    }

    [Fact]
    public void GarbagePdf_IsBroken()
    {
        using MemoryStream stream = new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.7\nthis is not a pdf at all"));

        Assert.Equal(ReadStatus.Broken, BookFileReader.Read(stream).Status);
    }
}

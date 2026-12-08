using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class KoReaderPositionsTests
{
    // Positions KOReader sent from a Kobo.
    [Theory]
    [InlineData(FileFormat.Epub, 131, "/body/DocFragment[11]/body/div/p[11]/text()[1].96", 10)]
    [InlineData(FileFormat.Epub, 131, "/body/DocFragment[20].0", 19)]
    [InlineData(FileFormat.Epub, 0, "/body/DocFragment[200].0", 199)]
    [InlineData(FileFormat.Pdf, 33, "12", 11)]
    [InlineData(FileFormat.Cbz, 40, "40", 39)]
    [InlineData(FileFormat.Cbz, 40, "1", 0)]
    public void Parse_PlacesTheString(FileFormat format, int resources, string progress, int index)
    {
        Assert.True(KoReaderPositions.TryParse(format, resources, progress, out int resourceIndex, out string anchor));
        Assert.Equal(index, resourceIndex);
        // EPUB strings are kept exactly; pages need none.
        Assert.Equal(format == FileFormat.Epub ? progress : null, anchor);
    }

    [Fact]
    public void Parse_Mobi_IsKeptAtTheStart()
    {
        Assert.True(KoReaderPositions.TryParse(FileFormat.Mobi, 0, "/html/body/p[40]/text().12", out int index, out string anchor));
        Assert.Equal((0, "/html/body/p[40]/text().12"), (index, anchor));
    }

    [Theory]
    [InlineData(FileFormat.Epub, 131, "/body/DocFragment[132].0")]
    [InlineData(FileFormat.Epub, 131, "/body/DocFragment[0].0")]
    [InlineData(FileFormat.Epub, 131, "/body/DocFragment[x].0")]
    [InlineData(FileFormat.Epub, 131, "12")]
    [InlineData(FileFormat.Epub, 131, "")]
    [InlineData(FileFormat.Pdf, 33, "34")]
    [InlineData(FileFormat.Pdf, 33, "0")]
    [InlineData(FileFormat.Pdf, 33, "-3")]
    [InlineData(FileFormat.Pdf, 33, "12.5")]
    [InlineData(FileFormat.Cbz, 40, "/body/DocFragment[1].0")]
    [InlineData(FileFormat.Mobi, 0, "12")]
    [InlineData(FileFormat.Azw3, 10, "/body/DocFragment[1].0")]
    public void Parse_AStringThatDoesntFit_IsRefused(FileFormat format, int resources, string progress)
    {
        Assert.False(KoReaderPositions.TryParse(format, resources, progress, out _, out _));
    }

    [Fact]
    public void Parse_TooLong_IsRefused()
    {
        Assert.False(KoReaderPositions.TryParse(FileFormat.Epub, 0, "/body/DocFragment[1]" + new string('x', ProgressService.MaxAnchor), out _, out _));
    }

    [Fact]
    public void Format_KOReadersOwnString_GoesBackAsItIs_AndTheWebReadersAsChapterOrPage()
    {
        KoSyncFileData epub = new KoSyncFileData { FileId = 5, Format = FileFormat.Epub };
        KoSyncFileData cbz = new KoSyncFileData { FileId = 6, Format = FileFormat.Cbz };
        KoSyncFileData mobi = new KoSyncFileData { FileId = 7, Format = FileFormat.Mobi };
        string pointer = "/body/DocFragment[11]/body/div/p[11]/text()[1].96";

        Assert.Equal(pointer, KoReaderPositions.Format(epub, new PositionData { FileId = 5, AnchorKind = AnchorKind.KoReaderXPointer, Anchor = pointer }));
        Assert.Equal("/body/DocFragment[20].0", KoReaderPositions.Format(epub,
            new PositionData { FileId = 5, ResourceIndex = 19, Progression = 0.6, AnchorKind = AnchorKind.Cfi, Anchor = "epubcfi(/6/40!/4/2)" }));
        Assert.Equal("14", KoReaderPositions.Format(cbz, new PositionData { FileId = 6, ResourceIndex = 13, AnchorKind = AnchorKind.None }));
        Assert.Equal("/html/body/p[2]", KoReaderPositions.Format(mobi,
            new PositionData { FileId = 7, AnchorKind = AnchorKind.KoReaderXPointer, Anchor = "/html/body/p[2]" }));
        // The web reader's MOBI places, and places in another file of the edition: nothing.
        Assert.Null(KoReaderPositions.Format(mobi, new PositionData { FileId = 7, ResourceIndex = 3, AnchorKind = AnchorKind.Cfi, Anchor = "epubcfi(/6/8!)" }));
        Assert.Null(KoReaderPositions.Format(epub, new PositionData { FileId = 9, ResourceIndex = 3, AnchorKind = AnchorKind.Cfi, Anchor = "epubcfi(/6/8!)" }));
    }
}

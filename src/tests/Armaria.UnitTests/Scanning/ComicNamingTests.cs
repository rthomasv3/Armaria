using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats.Models;
using Armaria.Server.Scanning;
using Armaria.Server.Scanning.Models;
using Xunit;

namespace Armaria.UnitTests.Scanning;

public sealed class ComicNamingTests
{
    [Theory]
    [InlineData("Berserk/Berserk v01.cbz")]
    [InlineData("Berserk/Berserk V01.cbz")]
    [InlineData("Berserk/Berserk Vol 01.cbz")]
    [InlineData("Berserk/Berserk Vol. 01.cbz")]
    [InlineData("Berserk/Berserk Vol.01.cbz")]
    [InlineData("Berserk/Berserk Vol01.cbz")]
    [InlineData("Berserk/Berserk Volume 01.cbz")]
    [InlineData("Berserk/Berserk volume 1.cbz")]
    [InlineData("Berserk/v01.cbz")]
    public void VolumeMarkers(string path)
    {
        ComicName name = Parse(path);

        Assert.Null(name.Problem);
        Assert.Equal("Berserk", name.Series);
        Assert.Equal(1, name.VolumeNumber);
        Assert.Equal(VolumeKind.Volume, name.VolumeKind);
        Assert.Null(name.ChapterNumber);
        Assert.False(name.IsSpecial);
    }

    [Theory]
    [InlineData("One Piece/One Piece ch001.cbz")]
    [InlineData("One Piece/One Piece CH001.cbz")]
    [InlineData("One Piece/One Piece Ch. 001.cbz")]
    [InlineData("One Piece/One Piece Ch 001.cbz")]
    [InlineData("One Piece/One Piece Chapter 001.cbz")]
    [InlineData("One Piece/One Piece chapter 1.cbz")]
    [InlineData("One Piece/One Piece c001.cbz")]
    public void ChapterMarkers(string path)
    {
        ComicName name = Parse(path);

        Assert.Equal(1, name.ChapterNumber);
        Assert.Null(name.VolumeNumber);
        Assert.Null(name.VolumeKind);
    }

    [Fact]
    public void VolumeAndChapter()
    {
        ComicName name = Parse("One Piece/One Piece v01 ch001.cbz");

        Assert.Equal(1, name.VolumeNumber);
        Assert.Equal(VolumeKind.Volume, name.VolumeKind);
        Assert.Equal(1, name.ChapterNumber);
    }

    [Fact]
    public void Issue_IsKeptAsTheVolumeNumber()
    {
        ComicName name = Parse("Batman/Batman #001.cbz");

        Assert.Equal(1, name.VolumeNumber);
        Assert.Equal(VolumeKind.Issue, name.VolumeKind);
        Assert.Null(name.ChapterNumber);
    }

    [Theory]
    [InlineData("S/S v000.cbz", 0.0, null)]
    [InlineData("S/S v10.5.cbz", 10.5, null)]
    [InlineData("S/S v010.5.cbz", 10.5, null)]
    [InlineData("S/S Vol. 0.5.cbz", 0.5, null)]
    [InlineData("S/S #0.cbz", 0.0, null)]
    [InlineData("S/S ch10.5.cbz", null, 10.5)]
    [InlineData("S/S v02 ch010.5.cbz", 2.0, 10.5)]
    public void ZeroDecimalsAndPadding(string path, double? volume, double? chapter)
    {
        ComicName name = Parse(path);

        Assert.Equal(volume, name.VolumeNumber);
        Assert.Equal(chapter, name.ChapterNumber);
        Assert.False(name.IsSpecial);
    }

    [Fact]
    public void DashSuffixAfterTheMarker_IsAVolumeLevelEdition()
    {
        ComicName name = Parse("Berserk/Berserk v01 - Color.cbz");

        Assert.Equal(1, name.VolumeNumber);
        Assert.Equal("Color", name.Edition);
        Assert.Equal("Standard", name.SeriesEdition);
        Assert.Equal("Berserk v01", name.TitleHint);
    }

    [Fact]
    public void NoSuffix_IsTheStandardEdition_AndStandardIsNormalized()
    {
        Assert.Equal("Standard", Parse("Berserk/Berserk v01.cbz").Edition);
        Assert.Equal("Standard", Parse("Berserk/Berserk v01 - standard.cbz").Edition);
    }

    [Fact]
    public void ChapterTitleInTheName_BecomesAnEdition()
    {
        // Documented: text after " - " is always an edition, so titles don't go in file names.
        ComicName name = Parse("One Piece/One Piece ch001 - Romance Dawn.cbz");

        Assert.Equal(1, name.ChapterNumber);
        Assert.Equal("Romance Dawn", name.Edition);
    }

    [Theory]
    [InlineData("Berserk/Berserk.cbz")]
    [InlineData("Batman/Batman 001.cbz")]           // no bare trailing numbers
    [InlineData("Berserk/Berserk v01 (2003).cbz")]  // the marker must end the name
    [InlineData("Akira/Akirav01.cbz")]              // the marker must start a word
    [InlineData("Berserk/Berserk v01 -Color.cbz")]  // the edition needs " - "
    [InlineData("Berserk/Berserk v1.2.3.cbz")]
    [InlineData("Gundam/Gundam 0079.cbz")]
    public void NamesWithoutAValidMarker_AreSpecials(string path)
    {
        ComicName name = Parse(path);

        Assert.Null(name.Problem);
        Assert.True(name.IsSpecial);
        Assert.Null(name.VolumeKind);
        Assert.Equal("Standard", name.Edition);
    }

    [Fact]
    public void Special_IsAllTitle_DashesIncluded()
    {
        ComicName name = Parse("Berserk/Berserk - Prototype.cbz");

        Assert.True(name.IsSpecial);
        Assert.Equal("Standard", name.Edition);
        Assert.Equal("Berserk - Prototype", name.TitleHint);
    }

    [Fact]
    public void FilesInTheSeriesFolder_AreTheStandardSeriesEdition()
    {
        ComicName name = Parse("Berserk/Berserk v01.cbz");

        Assert.Equal("Berserk", name.Series);
        Assert.Equal("Standard", name.SeriesEdition);
    }

    [Fact]
    public void OtherSubfolder_IsASeriesEdition()
    {
        ComicName deluxe = Parse("Berserk/Deluxe/Berserk Deluxe v01.cbz");
        ComicName standard = Parse("Berserk/standard/Berserk v01.cbz");

        Assert.Equal("Berserk", deluxe.Series);
        Assert.Equal("Deluxe", deluxe.SeriesEdition);
        Assert.Equal(1, deluxe.VolumeNumber);
        Assert.Equal("Standard", standard.SeriesEdition);
    }

    [Theory]
    [InlineData("One Piece/Vol 01/One Piece ch001.cbz")]
    [InlineData("One Piece/Vol. 01/One Piece ch001.cbz")]
    [InlineData("One Piece/Volume 1/One Piece ch001.cbz")]
    [InlineData("One Piece/v01/One Piece ch001.cbz")]
    [InlineData("One Piece/One Piece v01/One Piece ch001.cbz")]
    public void VolumeFolder_GivesTheVolume(string path)
    {
        ComicName name = Parse(path);

        Assert.Equal("One Piece", name.Series);
        Assert.Equal("Standard", name.SeriesEdition);
        Assert.Equal(1, name.VolumeNumber);
        Assert.Equal(VolumeKind.Volume, name.VolumeKind);
        Assert.Equal(1, name.ChapterNumber);
    }

    [Fact]
    public void FileNameVolume_BeatsTheVolumeFolder()
    {
        Assert.Equal(2, Parse("One Piece/Vol 01/One Piece v02 ch010.cbz").VolumeNumber);
    }

    [Fact]
    public void SeriesEditionWithVolumeFolders()
    {
        ComicName name = Parse("One Piece/Color/Vol 03/One Piece ch020.cbz");

        Assert.Null(name.Problem);
        Assert.Equal("One Piece", name.Series);
        Assert.Equal("Color", name.SeriesEdition);
        Assert.Equal(3, name.VolumeNumber);
        Assert.Equal(20, name.ChapterNumber);
    }

    [Theory]
    [InlineData("One Piece/Vol 01/Extras/One Piece ch001.cbz")]
    [InlineData("One Piece/Color/Extras/One Piece ch001.cbz")]
    [InlineData("One Piece/Color/Vol 01/Extras/One Piece ch001.cbz")]
    [InlineData("Manga/One Piece/Color/Vol 01/One Piece ch001.cbz")]
    public void OtherFolderShapes_DontFollowTheConvention(string path)
    {
        ComicName name = Parse(path);

        Assert.NotNull(name.Problem);
        Assert.Null(name.Series);
        Assert.Null(name.SeriesEdition);
        Assert.Null(name.Edition);
    }

    [Fact]
    public void LooseFile_SeriesFromComicInfoFirst()
    {
        ComicName name = Parse("Akira v01.cbz", new ComicInfoNames { Series = " AKIRA (Kodansha) " });

        Assert.Equal("AKIRA (Kodansha)", name.Series);
        Assert.Equal("Standard", name.SeriesEdition);
        Assert.Equal(1, name.VolumeNumber);
    }

    [Fact]
    public void LooseFile_SeriesFromTheTextBeforeTheMarker()
    {
        Assert.Equal("Akira", Parse("Akira v01.cbz").Series);
        Assert.Equal("Akira", Parse("Akira v02 - Color.cbz").Series);
        Assert.Equal("Akira", Parse("Akira v03.cbz", new ComicInfoNames { Series = "  " }).Series);
    }

    [Fact]
    public void LooseFile_WithoutAMarker_IsNamedFromTheWholeFileName()
    {
        ComicName name = Parse("Watchmen.cbz");

        Assert.Equal("Watchmen", name.Series);
        Assert.True(name.IsSpecial);
        Assert.Equal("v01", Parse("v01.cbz").Series);
    }

    [Fact]
    public void ComicInfoSeries_IsIgnoredInASeriesFolder()
    {
        Assert.Equal("Berserk", Parse("Berserk/Berserk v01.cbz", new ComicInfoNames { Series = "Other" }).Series);
    }

    [Fact]
    public void ComicInfoNumbers_FillInWhenThePathHasNone()
    {
        ComicName name = Parse("Berserk/Berserk.cbz", new ComicInfoNames { Volume = "3", Number = "12.5" });

        Assert.Equal(3, name.VolumeNumber);
        Assert.Equal(VolumeKind.Volume, name.VolumeKind);
        Assert.Equal(12.5, name.ChapterNumber);
        Assert.False(name.IsSpecial);
    }

    [Fact]
    public void ComicInfoNumbers_AreIgnoredWhenThePathHasAny()
    {
        ComicInfoNames info = new ComicInfoNames { Volume = "3", Number = "12" };

        ComicName fromName = Parse("Berserk/Berserk v01.cbz", info);
        ComicName fromFolder = Parse("One Piece/Vol 01/One Piece.cbz", info);

        Assert.Equal(1, fromName.VolumeNumber);
        Assert.Null(fromName.ChapterNumber);
        Assert.Equal(1, fromFolder.VolumeNumber);
        Assert.Null(fromFolder.ChapterNumber);
    }

    [Fact]
    public void ComicInfoNumbers_OnlyPlainNumbersCount()
    {
        ComicName name = Parse("Berserk/Berserk.cbz", new ComicInfoNames { Volume = "2016-2018", Number = "½" });

        Assert.True(name.IsSpecial);
        Assert.Null(name.VolumeKind);
    }

    [Fact]
    public void ComicInfoNumberOnly_IsAChapter()
    {
        ComicName name = Parse("Berserk/Berserk.cbz", new ComicInfoNames { Number = " 7 " });

        Assert.Null(name.VolumeNumber);
        Assert.Null(name.VolumeKind);
        Assert.Equal(7, name.ChapterNumber);
    }

    [Fact]
    public void Underscores_AreSpaces()
    {
        ComicName file = Parse("One_Piece/One_Piece_v01_ch001_-_Color.cbz");
        ComicName folder = Parse("One_Piece/Full_Color/Vol_02/One_Piece_ch010.cbz");
        ComicName loose = Parse("One_Piece_v03_.cbz");

        Assert.Equal("One Piece", file.Series);
        Assert.Equal(1, file.VolumeNumber);
        Assert.Equal(1, file.ChapterNumber);
        Assert.Equal("Color", file.Edition);
        Assert.Equal("One Piece v01 ch001", file.TitleHint);
        Assert.Equal("Full Color", folder.SeriesEdition);
        Assert.Equal(2, folder.VolumeNumber);
        Assert.Equal("One Piece", loose.Series);
        Assert.Equal(3, loose.VolumeNumber);
    }

    [Fact]
    public void Dots_StayLiteral()
    {
        ComicName dotted = Parse("Dr. Stone/Dr.Stone.v01.cbz");
        ComicName loose = Parse("Dr. Stone v01.cbz");

        Assert.True(dotted.IsSpecial);
        Assert.Equal("Dr. Stone", dotted.Series);
        Assert.Equal("Dr. Stone", loose.Series);
        Assert.Equal(1, loose.VolumeNumber);
    }

    [Fact]
    public void ExtensionIsIgnored()
    {
        Assert.Equal(1, Parse("Berserk/Berserk v01.pdf").VolumeNumber);
        Assert.Equal("Berserk v01", Parse("Berserk/Berserk v01.cbz").TitleHint);
    }

    private static ComicName Parse(string path, ComicInfoNames info = null)
    {
        return ComicNaming.Parse(path, info);
    }
}

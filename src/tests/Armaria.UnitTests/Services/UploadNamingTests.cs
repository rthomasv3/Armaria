using System.Text;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class UploadNamingTests
{
    [Theory]
    [InlineData("Dune", "Dune")]
    [InlineData("  Dune  ", "Dune")]
    [InlineData("Dune: Messiah", "Dune Messiah")]
    [InlineData("AC/DC", "AC DC")]
    [InlineData("Who? What* \"When\" <Where> |Why\\", "Who What When Where Why")]
    [InlineData("What If...?", "What If")]
    [InlineData(".hack//Sign", "hack Sign")]
    [InlineData("Dr. Stone", "Dr. Stone")]
    [InlineData("Tab\there\nnew", "Tab here new")]
    [InlineData("a    b", "a b")]
    [InlineData("???", "")]
    [InlineData(" . ", "")]
    [InlineData(null, "")]
    public void SafeName_KeepsWhatAShareAccepts(string typed, string expected)
    {
        Assert.Equal(expected, UploadNaming.SafeName(typed));
    }

    [Fact]
    public void SafeName_IsCutToTheByteLimit_WithoutSplittingACharacter()
    {
        string japanese = new string('本', 100);
        string emoji = string.Concat(System.Linq.Enumerable.Repeat("📚", 60));

        Assert.Equal(60, UploadNaming.SafeName(japanese).Length);
        Assert.Equal(180, Encoding.UTF8.GetByteCount(UploadNaming.SafeName(japanese)));
        Assert.Equal(45 * 2, UploadNaming.SafeName(emoji).Length);
        Assert.Equal(new string('a', 180), UploadNaming.SafeName(new string('a', 300)));
        Assert.Equal(new string('a', 179), UploadNaming.SafeName(new string('a', 179) + " b"));
    }

    [Fact]
    public void SafeSeriesName_WritesUnderscoresAsTheSpacesTheyreReadAs()
    {
        Assert.Equal("One Piece", UploadNaming.SafeSeriesName("One_Piece"));
        Assert.Equal("One Piece", UploadNaming.SafeSeriesName(" One__Piece_ "));
    }

    [Fact]
    public void BookFileName_IsTheFolderName_WithTheEditionAfterIt()
    {
        Assert.Equal("Dune.epub", UploadNaming.BookFileName("Dune", null, FileFormat.Epub));
        Assert.Equal("Dune - Illustrated.azw3", UploadNaming.BookFileName("Dune", "Illustrated", FileFormat.Azw3));
    }

    [Theory]
    [InlineData(UploadComicKind.Volume, "3", null, "One Piece v03.cbz")]
    [InlineData(UploadComicKind.Volume, "003", null, "One Piece v03.cbz")]
    [InlineData(UploadComicKind.Volume, "100", null, "One Piece v100.cbz")]
    [InlineData(UploadComicKind.Volume, "10.5", null, "One Piece v10.5.cbz")]
    [InlineData(UploadComicKind.Volume, "10.50", null, "One Piece v10.5.cbz")]
    [InlineData(UploadComicKind.Volume, "0", null, "One Piece v00.cbz")]
    [InlineData(UploadComicKind.Chapter, "12", null, "One Piece ch012.cbz")]
    [InlineData(UploadComicKind.Chapter, "1054", null, "One Piece ch1054.cbz")]
    [InlineData(UploadComicKind.Issue, "5", null, "One Piece #005.cbz")]
    [InlineData(UploadComicKind.Volume, "3", "Color", "One Piece v03 - Color.cbz")]
    [InlineData(UploadComicKind.None, "", null, "One Piece.cbz")]
    [InlineData(UploadComicKind.None, "", "Color", "One Piece.cbz")]
    public void ComicFileName_FollowsTheNamingConvention(UploadComicKind kind, string number, string edition, string expected)
    {
        Assert.Equal(expected, UploadNaming.ComicFileName("One Piece", kind, number, edition, FileFormat.Cbz));
    }

    [Theory]
    [InlineData("3", true)]
    [InlineData("003", true)]
    [InlineData("10.5", true)]
    [InlineData("0", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("three", false)]
    [InlineData("-1", false)]
    [InlineData("1.", false)]
    [InlineData(".5", false)]
    [InlineData("1,5", false)]
    [InlineData("٣", false)]
    [InlineData("12345678901", false)]
    public void IsNumber_TakesOnlyPlainNumbers(string text, bool expected)
    {
        Assert.Equal(expected, UploadNaming.IsNumber(text));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("  ", null)]
    [InlineData("standard", null)]
    [InlineData(" Illustrated ", "Illustrated")]
    [InlineData("10th: Anniversary", "10th Anniversary")]
    public void EditionOrNull_TheUsualEditionHasNoName(string typed, string expected)
    {
        Assert.Equal(expected, UploadNaming.EditionOrNull(typed));
    }
}

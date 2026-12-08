using System.Collections.Generic;
using System.Linq;
using Armaria.Server.Formats.Models;
using Armaria.Server.Scanning;
using Armaria.Server.Scanning.Models;
using Xunit;

namespace Armaria.UnitTests.Scanning;

public sealed class ComicGrouperTests
{
    [Fact]
    public void SameNumber_IsOneBook_SuffixesAreEditions_FormatsShareAnEdition()
    {
        FoundBook book = Assert.Single(Group("Berserk/Berserk v01.pdf", "Berserk/Berserk v01 - Color.cbz", "Berserk/Berserk v01.cbz", "Berserk/Berserk Vol. 1 - Color.pdf"));

        Assert.Equal(new[] { "Standard", "Color" }, book.Editions.Select(e => e.Name));
        Assert.Equal(new[] { "Berserk v01.cbz", "Berserk v01.pdf" }, book.Editions[0].Files.Select(f => f.Name));
        Assert.Equal(new[] { "Berserk v01 - Color.cbz", "Berserk Vol. 1 - Color.pdf" }, book.Editions[1].Files.Select(f => f.Name));
        Assert.Equal("Berserk", book.Comic.Series);
        Assert.Equal(1, book.Comic.VolumeNumber);
    }

    [Fact]
    public void Specials_AreOneBookPerName()
    {
        List<FoundBook> books = Group("Berserk/Berserk - Prototype.cbz", "Berserk/Berserk - Prototype.pdf", "Berserk/Berserk - Gallery.cbz");

        Assert.Equal(2, books.Count);
        Assert.Equal(new[] { 1, 2 }, books.Select(b => b.Editions.Single().Files.Count).OrderBy(n => n));
        Assert.All(books, b => Assert.True(b.Comic.IsSpecial));
    }

    [Fact]
    public void SeriesEditionsAndSeriesNames_SeparateBooks_IgnoringCase()
    {
        List<FoundBook> books = Group("Berserk/Berserk v01.cbz", "Berserk/Deluxe/Berserk v01.cbz", "berserk v01.cbz");

        Assert.Equal(2, books.Count);
        Assert.Equal(2, books.Single(b => b.Comic.SeriesEdition == "Standard").Editions.Single().Files.Count);
    }

    [Fact]
    public void ComicInfo_IsOnlyAskedForWhereThePathCantSay()
    {
        List<string> asked = new List<string>();
        Group(path =>
        {
            asked.Add(path);
            return null;
        }, "Berserk/Berserk v01.cbz", "Berserk/Berserk Extra.cbz", "Akira v01.cbz", "Too/Many/Folders/Here/x v01.cbz");

        Assert.Equal(new[] { "Akira v01.cbz", "Berserk/Berserk Extra.cbz" }, asked.OrderBy(p => p));
    }

    [Fact]
    public void ComicInfoNumbers_PlaceAnUnmarkedFile()
    {
        FoundBook book = Assert.Single(Group(_ => new ComicInfoNames { Volume = "3" }, "Berserk/Berserk Extra.cbz"));

        Assert.Equal(3, book.Comic.VolumeNumber);
        Assert.False(book.Comic.IsSpecial);
    }

    private static List<FoundBook> Group(params string[] paths)
    {
        return Group(_ => null, paths);
    }

    private static List<FoundBook> Group(System.Func<string, ComicInfoNames> comicInfo, params string[] paths)
    {
        IEnumerable<FoundFile> files = paths.OrderBy(p => p, System.StringComparer.Ordinal)
            .Select(p => new FoundFile { RelativePath = p, Kind = FoundFileKind.Book });
        return ComicGrouper.Group(files, file => comicInfo(file.RelativePath));
    }
}

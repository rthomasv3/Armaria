using System.Collections.Generic;
using System.Linq;
using Armaria.Server.Scanning;
using Armaria.Server.Scanning.Models;
using Xunit;

namespace Armaria.UnitTests.Scanning;

public sealed class BookGrouperTests
{
    [Fact]
    public void FileNamedLikeItsFolder_IsThatBooksStandardEdition()
    {
        FoundBook book = Assert.Single(Group("Frank Herbert/Dune/Dune.epub"));

        Assert.Equal("Frank Herbert/Dune", book.Key);
        Assert.Equal("Dune", book.TitleHint);
        FoundEdition edition = Assert.Single(book.Editions);
        Assert.Equal("Standard", edition.Name);
        Assert.Equal("Frank Herbert/Dune/Dune.epub", Assert.Single(edition.Files).RelativePath);
    }

    [Fact]
    public void ParentFoldersDontMatter()
    {
        Assert.Equal("Dune", Assert.Single(Group("Dune/Dune.epub")).Key);
        Assert.Equal("a/b/c/Dune", Assert.Single(Group("a/b/c/Dune/Dune.epub")).Key);
    }

    [Fact]
    public void SameNameOtherFormats_AreOneEditionInDefaultFileOrder()
    {
        FoundBook book = Assert.Single(Group("Dune/Dune.pdf", "Dune/Dune.mobi", "Dune/Dune.epub", "Dune/Dune.azw3"));

        FoundEdition edition = Assert.Single(book.Editions);
        Assert.Equal(new[] { "Dune.epub", "Dune.azw3", "Dune.mobi", "Dune.pdf" }, edition.Files.Select(f => f.Name));
    }

    [Fact]
    public void DashSuffix_IsAnEdition_StandardFirst()
    {
        FoundBook book = Assert.Single(Group(
            "Dune/Dune - Illustrated.epub",
            "Dune/Dune - Collector's Edition.epub",
            "Dune/Dune - Collector's Edition.mobi",
            "Dune/Dune.epub"));

        Assert.Equal(new[] { "Standard", "Collector's Edition", "Illustrated" }, book.Editions.Select(e => e.Name));
        Assert.Equal(2, book.Editions[1].Files.Count);
    }

    [Fact]
    public void EditionWithoutStandard_IsStillOneBook()
    {
        FoundBook book = Assert.Single(Group("Dune/Dune - Illustrated.epub"));

        Assert.Equal("Illustrated", Assert.Single(book.Editions).Name);
    }

    [Fact]
    public void MatchingIgnoresCase()
    {
        FoundBook book = Assert.Single(Group("Dune/dune.epub", "Dune/DUNE - illustrated.epub", "Dune/Dune - Illustrated.mobi"));

        Assert.Equal(new[] { "Standard", "illustrated" }, book.Editions.Select(e => e.Name));
        Assert.Equal(2, book.Editions[1].Files.Count);
    }

    [Theory]
    [InlineData("Dune/Dune Messiah.epub")]
    [InlineData("Dune/Dune-Messiah.epub")]
    [InlineData("Dune/Dune - .epub")]
    [InlineData("Dune/Children of Dune.epub")]
    public void OtherNamesInABookFolder_AreBooksOfTheirOwn(string path)
    {
        List<FoundBook> books = Group("Dune/Dune.epub", path);

        Assert.Equal(2, books.Count);
        FoundBook other = books.Single(b => b.Key == path);
        Assert.Equal(System.IO.Path.GetFileNameWithoutExtension(path), other.TitleHint);
        Assert.Equal("Standard", Assert.Single(other.Editions).Name);
    }

    [Fact]
    public void LooseFiles_AreEachTheirOwnBook_EvenWithTheSameName()
    {
        List<FoundBook> books = Group("Misc/Dune.epub", "Misc/Dune.mobi", "Misc/Neuromancer.epub");

        Assert.Equal(new[] { "Misc/Dune.epub", "Misc/Dune.mobi", "Misc/Neuromancer.epub" }, books.Select(b => b.Key));
        Assert.Equal("Dune", books[0].TitleHint);
    }

    [Fact]
    public void FilesInTheRoot_AreEachTheirOwnBook()
    {
        List<FoundBook> books = Group("Dune.epub", "Dune - Illustrated.epub");

        Assert.Equal(2, books.Count);
        Assert.All(books, b => Assert.Equal("Standard", Assert.Single(b.Editions).Name));
    }

    [Fact]
    public void UnsupportedFiles_AreLeftOut()
    {
        List<FoundFile> files = new List<FoundFile>
        {
            File("Dune/Dune.epub"),
            new FoundFile { RelativePath = "Dune/Dune.cbz", Kind = FoundFileKind.Unsupported },
        };

        FoundBook book = Assert.Single(BookGrouper.Group(files));
        Assert.Single(Assert.Single(book.Editions).Files);
    }

    [Theory]
    [InlineData("Frank Herbert/Dune", "Dune.epub", true, "Standard")]
    [InlineData("Frank Herbert/Dune", "dune.MOBI", true, "Standard")]
    [InlineData("Dune", "Dune - Illustrated.epub", true, "Illustrated")]
    [InlineData("Dune", "Dune - .epub", false, null)]
    [InlineData("Dune", "Dune Messiah.epub", false, null)]
    [InlineData("Frank Herbert", "Dune.epub", false, null)]
    [InlineData("", "Dune.epub", false, null)]
    public void MatchFolder_SaysWhetherAFileIsItsFoldersBook(string folder, string fileName, bool matches, string edition)
    {
        Assert.Equal(matches, BookGrouper.MatchFolder(folder, fileName, out string found));
        Assert.Equal(edition, found);
    }

    private static List<FoundBook> Group(params string[] paths)
    {
        return BookGrouper.Group(paths.Select(File));
    }

    private static FoundFile File(string path)
    {
        return new FoundFile { RelativePath = path, Kind = FoundFileKind.Book };
    }
}

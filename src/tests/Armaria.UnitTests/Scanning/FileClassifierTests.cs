using System.Linq;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Scanning;
using Armaria.Server.Scanning.Models;
using Xunit;

namespace Armaria.UnitTests.Scanning;

public sealed class FileClassifierTests
{
    [Theory]
    [InlineData("Dune.epub")]
    [InlineData("Dune.EPUB")]
    [InlineData("Dune.mobi")]
    [InlineData("Dune.azw3")]
    [InlineData("Dune.pdf")]
    public void BookExtensions(string name)
    {
        Assert.Equal(FoundFileKind.Book, FileClassifier.Classify(name, out string problem));
        Assert.Null(problem);
    }

    [Theory]
    [InlineData("a.cbz")]
    [InlineData("a.cbr")]
    [InlineData("a.cb7")]
    [InlineData("a.azw")]
    [InlineData("a.kfx")]
    [InlineData("a.djvu")]
    [InlineData("a.fb2")]
    [InlineData("a.LIT")]
    public void KnownUnsupported_HaveAReason(string name)
    {
        Assert.Equal(FoundFileKind.Unsupported, FileClassifier.Classify(name, out string problem));
        Assert.False(string.IsNullOrEmpty(problem));
    }

    [Theory]
    [InlineData("cover.jpg")]
    [InlineData("metadata.opf")]
    [InlineData("movie.nfo")]
    [InlineData("notes.txt")]
    [InlineData("metadata.db")]
    [InlineData("epub")]
    [InlineData(".epub")]
    [InlineData(".hidden.epub")]
    [InlineData(".DS_Store")]
    public void EverythingElse_IsIgnored(string name)
    {
        Assert.Null(FileClassifier.Classify(name, out _));
    }

    [Theory]
    [InlineData("Berserk v01.cbz")]
    [InlineData("Berserk v01.CBZ")]
    [InlineData("Berserk v01.epub")]
    [InlineData("Berserk v01.pdf")]
    public void ComicExtensions(string name)
    {
        Assert.Equal(FoundFileKind.Book, FileClassifier.Classify(name, LibraryType.Comics, out string problem));
        Assert.Null(problem);
    }

    [Theory]
    [InlineData("Dune.mobi", "MOBI books belong in a Books library.")]
    [InlineData("Dune.azw3", "AZW3 books belong in a Books library.")]
    [InlineData("a.cbr", "CBR comics aren't supported; convert them to CBZ.")]
    [InlineData("a.cb7", "CB7 comics aren't supported; convert them to CBZ.")]
    public void InAComicsLibrary_BookFormatsAndOtherArchives_HaveAReason(string name, string reason)
    {
        Assert.Equal(FoundFileKind.Unsupported, FileClassifier.Classify(name, LibraryType.Comics, out string problem));
        Assert.Equal(reason, problem);
    }

    [Theory]
    [InlineData(FileFormat.Cbz, LibraryType.Comics, true)]
    [InlineData(FileFormat.Cbz, LibraryType.Books, true)]
    [InlineData(FileFormat.Epub, LibraryType.Comics, true)]
    [InlineData(FileFormat.Epub, LibraryType.Books, false)]
    [InlineData(FileFormat.Pdf, LibraryType.Comics, false)]
    [InlineData(FileFormat.Mobi, LibraryType.Books, false)]
    public void ReadsAsPages_ACbzAnywhere_AndAnEpubInAComicsLibrary(FileFormat format, LibraryType type, bool pages)
    {
        Assert.Equal(pages, FileClassifier.ReadsAsPages(format, type));
    }

    [Fact]
    public void InAComicsLibrary_TheFormatOrderIsCbzEpubPdf()
    {
        Assert.Equal(new[] { 0, 1, 2, -1 }, new[] { ".cbz", ".EPUB", ".pdf", ".mobi" }.Select(e => FileClassifier.FormatRank(e, LibraryType.Comics)));
    }

    [Theory]
    [InlineData(FileFormat.Cbz, LibraryType.Books, "Comic archives belong in a Comics library.")]
    [InlineData(FileFormat.Epub, LibraryType.Comics, null)]
    [InlineData(FileFormat.Azw3, LibraryType.Comics, "AZW3 books belong in a Books library.")]
    [InlineData(FileFormat.Mobi, LibraryType.Comics, "MOBI books belong in a Books library.")]
    [InlineData(FileFormat.Pdf, LibraryType.Comics, null)]
    [InlineData(FileFormat.Cbz, LibraryType.Comics, null)]
    [InlineData(FileFormat.Pdf, LibraryType.Books, null)]
    [InlineData(FileFormat.Epub, LibraryType.Books, null)]
    public void FormatMismatch_ByContent(FileFormat format, LibraryType type, string problem)
    {
        Assert.Equal(problem, FileClassifier.FormatMismatch(format, type));
    }
}

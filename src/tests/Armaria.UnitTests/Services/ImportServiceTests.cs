using System;
using System.Collections.Generic;
using System.IO;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Armaria.UnitTests.Formats;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class ImportServiceTests
{
    private static readonly LibraryData Library = new LibraryData { Id = 7, Name = "Books", RootPath = "/library/Books", Type = LibraryType.Books };

    private readonly FakeFileSystem _fileSystem = new FakeFileSystem();
    private readonly FakeImportRepository _imports = new FakeImportRepository();
    private readonly FakeCoverService _covers = new FakeCoverService();
    private readonly FakeCoverQueue _coverQueue = new FakeCoverQueue();
    private readonly ImportService _service;

    public ImportServiceTests()
    {
        _service = new ImportService(_imports, _fileSystem, _covers, _coverQueue);
    }

    private const string RichOpf = @"<?xml version=""1.0""?>
<package xmlns=""http://www.idpf.org/2007/opf"" xmlns:opf=""http://www.idpf.org/2007/opf"" version=""2.0"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/"">
    <dc:title>The Way of Kings</dc:title>
    <dc:creator opf:role=""aut"">Sanderson, Brandon</dc:creator>
    <dc:creator opf:role=""aut"">Brandon Sanderson</dc:creator>
    <dc:contributor opf:role=""ill"" opf:file-as=""Robin Hobb"">Robin Hobb</dc:contributor>
    <dc:subject>Sci-Fi</dc:subject>
    <dc:subject>Fantasy</dc:subject>
    <dc:subject>Epic</dc:subject>
    <dc:subject>fantasy</dc:subject>
    <dc:subject>Cyberpunk</dc:subject>
    <dc:publisher>Tor</dc:publisher>
    <dc:date>2010-08-31</dc:date>
    <dc:identifier opf:scheme=""ISBN"">9780765326355</dc:identifier>
    <dc:language>en</dc:language>
    <meta name=""calibre:series"" content=""The Stormlight Archive""/>
    <meta name=""calibre:series_index"" content=""1.0""/>
  </metadata>
  <manifest><item id=""c1"" href=""c1.xhtml"" media-type=""application/xhtml+xml""/></manifest>
  <spine><itemref idref=""c1""/></spine>
</package>";

    [Fact]
    public void NewBook_MapsEverything()
    {
        AddFile("Sanderson/Way of Kings/Way of Kings.epub", TestBooks.Epub(opf: RichOpf));
        _imports.GenreNames.Add("Cyberpunk");

        ImportResult result = Import("Sanderson/Way of Kings/Way of Kings.epub");

        Assert.Equal(ImportStatus.Imported, result.Status);
        ImportData data = Assert.Single(_imports.Imports);
        Assert.Equal("The Way of Kings", data.Book.Title);
        Assert.Equal("Way of Kings, The", data.Book.SortTitle);
        Assert.Equal(FileFormat.Epub, data.Format);
        Assert.Equal(7, data.StoredFile.LibraryId);
        Assert.Equal("Sanderson/Way of Kings/Way of Kings.epub", data.StoredFile.RelativePath);
        Assert.Equal(64, data.StoredFile.Sha256.Length);
        Assert.Equal(32, data.StoredFile.KoreaderMd5.Length);
        Assert.Equal(1000, data.StoredFile.ModifiedAt);
        Assert.Single(data.Resources);

        // "Sanderson, Brandon" is flipped and then matches the second creator: one author.
        ContributorData author = data.Contributors[0];
        Assert.Equal("Brandon Sanderson", author.Name);
        Assert.Equal("Sanderson, Brandon", author.SortName);
        Assert.Equal(2, data.Contributors.Count);
        Assert.Equal("Hobb, Robin", data.Contributors[1].SortName);
        Assert.Equal("ill", data.Contributors[1].Role);

        Assert.Equal(new[] { "Science Fiction", "Fantasy", "Cyberpunk" }, data.Genres);
        Assert.Equal(new[] { "Epic" }, data.Tags);
        SeriesEntryData series = Assert.Single(data.Series);
        Assert.Equal("Stormlight Archive, The", series.SortName);
        Assert.Equal(1.0, series.Position);

        Assert.Equal("Standard", data.Edition.Name);
        Assert.Null(data.Edition.PrivateToUserId);
        Assert.Equal("Tor", data.Edition.Publisher);
        Assert.Equal(2010, data.Edition.PublishedYear);
        Assert.Equal("9780765326355", data.Edition.Isbn);
        Assert.Equal("en", data.Edition.Language);
    }

    [Fact]
    public void Comic_MapsPagesAndReadingDirection()
    {
        string comicInfo = TestComics.ComicInfo(
            "<Title>The Black Swordsman</Title><Series>Berserk</Series><Writer>Kentaro Miura</Writer><Manga>YesAndRightToLeft</Manga>",
            @"<Page Image=""1"" DoublePage=""True"" />");
        AddFile("Berserk/Berserk v01.cbz", TestComics.Cbz(
            TestComics.Text("ComicInfo.xml", comicInfo),
            ("p01.jpg", TestComics.Jpeg(1131, 1600)),
            ("p02.jpg", TestComics.Jpeg(2262, 1600))));

        ImportResult result = Import("Berserk/Berserk v01.cbz");

        Assert.Equal(ImportStatus.Imported, result.Status);
        ImportData data = Assert.Single(_imports.Imports);
        Assert.Equal(FileFormat.Cbz, data.Format);
        Assert.Equal("The Black Swordsman", data.Book.Title);
        Assert.Equal(ReadingDirection.RightToLeft, data.Book.ReadingDirection);
        Assert.Equal(2, data.Edition.PageCount);
        Assert.Empty(data.Series);
        Assert.Equal("Kentaro Miura", Assert.Single(data.Contributors).Name);
        Assert.Equal(2, data.Resources.Count);
        Assert.Equal("p02.jpg", data.Resources[1].EntryName);
        Assert.Equal(2262, data.Resources[1].Width);
        Assert.Equal(1600, data.Resources[1].Height);
        Assert.False(data.Resources[0].DoublePage);
        Assert.True(data.Resources[1].DoublePage);
        Assert.Single(_covers.Stored);
    }

    [Fact]
    public void EmbeddedCover_IsStoredAndLinked()
    {
        AddFile("a.epub", TestBooks.Epub(new Dictionary<string, string> { ["OEBPS/cover.jpg"] = "fake image bytes" }, CoverOpf));

        Import("a.epub");

        Assert.Single(_covers.Stored);
        Assert.Same(_covers.NextCover, _imports.Imports[0].Cover);
        Assert.Equal(CoverSource.Embedded, _imports.Imports[0].Cover.Source);
        // Queued for its sizes only once the import is saved.
        Assert.Same(_covers.NextCover, Assert.Single(_coverQueue.Queued));
    }

    [Fact]
    public void UndecodableCover_ImportsWithoutCover()
    {
        _covers.NextCover = null;
        AddFile("a.epub", TestBooks.Epub(new Dictionary<string, string> { ["OEBPS/cover.jpg"] = "not an image" }, CoverOpf));

        ImportResult result = Import("a.epub");

        Assert.Equal(ImportStatus.Imported, result.Status);
        Assert.Null(_imports.Imports[0].Cover);
    }

    [Fact]
    public void CoverProcessingThrows_ImportsWithoutCover()
    {
        _covers.Throw = true;
        AddFile("a.epub", TestBooks.Epub(new Dictionary<string, string> { ["OEBPS/cover.jpg"] = "x" }, CoverOpf));

        Assert.Equal(ImportStatus.Imported, Import("a.epub").Status);
        Assert.Null(_imports.Imports[0].Cover);
    }

    [Fact]
    public void NoEmbeddedCover_NoCoverStored()
    {
        AddFile("a.epub", TestBooks.Epub());

        Import("a.epub");

        Assert.Empty(_covers.Stored);
        Assert.Null(_imports.Imports[0].Cover);
        Assert.Empty(_coverQueue.Queued);
    }

    private const string CoverOpf = @"<?xml version=""1.0""?>
<package xmlns=""http://www.idpf.org/2007/opf"" version=""3.0"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/""><dc:title>Covered</dc:title></metadata>
  <manifest>
    <item id=""c1"" href=""c1.xhtml"" media-type=""application/xhtml+xml""/>
    <item id=""img"" href=""cover.jpg"" media-type=""image/jpeg"" properties=""cover-image""/>
  </manifest>
  <spine><itemref idref=""c1""/></spine>
</package>";

    [Fact]
    public void NoTitle_UsesFileName()
    {
        string opf = TestBooks.MinimalOpf.Replace("<dc:title>Test Book</dc:title>", "");
        AddFile("Misc/The_Untitled_Thing.epub", TestBooks.Epub(opf: opf));

        Import("Misc/The_Untitled_Thing.epub");

        BookData book = _imports.Imports[0].Book;
        Assert.Equal("The Untitled Thing", book.Title);
        Assert.Equal("Untitled Thing, The", book.SortTitle);
    }

    [Fact]
    public void PrivateEditionWithName()
    {
        AddFile("a.epub", TestBooks.Epub());

        _service.ImportFile(new ImportRequest { Library = Library, RelativePath = "a.epub", EditionName = " Collector's Edition ", PrivateToUserId = 3 });

        EditionData edition = _imports.Imports[0].Edition;
        Assert.Equal("Collector's Edition", edition.Name);
        Assert.Equal(3, edition.PrivateToUserId);
    }

    [Fact]
    public void ExistingEdition_AddsOnlyTheFile()
    {
        AddFile("a.epub", TestBooks.Epub(opf: RichOpf));

        _service.ImportFile(new ImportRequest { Library = Library, RelativePath = "a.epub", ExistingEditionId = 42 });

        ImportData data = _imports.Imports[0];
        Assert.Equal(42, data.ExistingEditionId);
        Assert.Null(data.Book);
        Assert.Null(data.Edition);
        Assert.Null(data.Cover);
        Assert.Empty(_covers.Stored);
        Assert.Empty(data.Contributors);
        Assert.Empty(data.Genres);
        Assert.NotNull(data.StoredFile);
        Assert.Single(data.Resources);
    }

    [Fact]
    public void DrmFile_IsProtectedAndNotImported()
    {
        AddFile("locked.epub", TestBooks.Epub(new Dictionary<string, string> { ["META-INF/rights.xml"] = "<rights/>" }));

        ImportResult result = Import("locked.epub");

        Assert.Equal(ImportStatus.Protected, result.Status);
        Assert.Equal("Test Book", result.Info.Title);
        Assert.Empty(_imports.Imports);
    }

    [Fact]
    public void UnsupportedFile_IsNotImported()
    {
        _fileSystem.Files["/library/Books/notes.txt"] = new byte[] { (byte)'h', (byte)'i' };

        ImportResult result = Import("notes.txt");

        Assert.Equal(ImportStatus.Unsupported, result.Status);
        Assert.NotNull(result.Problem);
        Assert.Empty(_imports.Imports);
    }

    [Fact]
    public void MissingFile_IsMissing()
    {
        Assert.Equal(ImportStatus.Missing, Import("gone.epub").Status);
    }

    [Theory]
    [InlineData("../escape.epub")]
    [InlineData("a/../../escape.epub")]
    [InlineData("/etc/passwd")]
    [InlineData("")]
    public void PathsOutsideTheLibrary_AreRejected(string path)
    {
        Assert.Throws<ArgumentException>(() => Import(path));
    }

    [Fact]
    public void NewBook_WithGivenDetails_UsesThemInPlaceOfTheFilesOwn()
    {
        AddFile("x/x.epub", TestBooks.Epub(opf: RichOpf));

        ImportResult result = _service.ImportFile(new ImportRequest
        {
            Library = Library,
            RelativePath = "x/x.epub",
            UploadedByUserId = 4,
            Details = new ImportDetails
            {
                Title = "The Way of Queens",
                Authors = new List<string> { "Jane Doe", "brandon sanderson", "Jane Doe" },
                Series = new List<SeriesEdit> { new SeriesEdit { Name = "The Other Archive", Position = 2.5 }, new SeriesEdit { Name = "No Position" } },
            },
        });

        Assert.Equal(ImportStatus.Imported, result.Status);
        ImportData data = Assert.Single(_imports.Imports);
        Assert.Equal(4, data.StoredFile.UploadedByUserId);
        Assert.Equal("The Way of Queens", data.Book.Title);
        Assert.Equal("Way of Queens, The", data.Book.SortTitle);
        // The given authors, as given, in their order; one the file names keeps its sort
        // name. The file's illustrator stays; its other author doesn't come back.
        Assert.Equal(new[] { "Jane Doe|Doe, Jane|aut", "brandon sanderson|Sanderson, Brandon|aut", "Robin Hobb|Hobb, Robin|ill" },
            data.Contributors.ConvertAll(c => $"{c.Name}|{c.SortName}|{c.Role}"));
        Assert.Equal(new[] { "The Other Archive|Other Archive, The|2.5", "No Position|No Position|" },
            data.Series.ConvertAll(s => $"{s.Name}|{s.SortName}|{s.Position?.ToString(System.Globalization.CultureInfo.InvariantCulture)}"));
        // Everything else is still the file's.
        Assert.Equal("Tor", data.Edition.Publisher);
        Assert.Equal(new[] { "Science Fiction", "Fantasy" }, data.Genres);
    }

    [Fact]
    public void GivenDetails_WithNoAuthors_LeaveTheBookWithoutAny()
    {
        AddFile("x/x.epub", TestBooks.Epub(opf: RichOpf));

        _service.ImportFile(new ImportRequest { Library = Library, RelativePath = "x/x.epub", Details = new ImportDetails { Title = "The Way of Kings" } });

        ImportData data = Assert.Single(_imports.Imports);
        // The same title as the file's: its sort title still applies.
        Assert.Equal("Way of Kings, The", data.Book.SortTitle);
        Assert.Equal(new[] { "Robin Hobb|ill" }, data.Contributors.ConvertAll(c => $"{c.Name}|{c.Role}"));
        Assert.Empty(data.Series);
        Assert.Null(data.StoredFile.UploadedByUserId);
    }

    private ImportResult Import(string relativePath)
    {
        return _service.ImportFile(new ImportRequest { Library = Library, RelativePath = relativePath });
    }

    private void AddFile(string relativePath, MemoryStream content)
    {
        _fileSystem.Files["/library/Books/" + relativePath] = content.ToArray();
    }
}

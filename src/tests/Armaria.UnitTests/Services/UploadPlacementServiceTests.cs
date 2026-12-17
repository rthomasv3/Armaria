using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Scanning;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.DataAccess;
using Armaria.UnitTests.Fakes;
using Armaria.UnitTests.Formats;
using Armaria.UnitTests.Imaging;
using Xunit;

namespace Armaria.UnitTests.Services;

// Where an upload would go, against a real (in-memory) database filled by the real scanner.
// Most tests end by putting the file where the plan says and scanning: the library must
// then look the way the plan said it would, since an upload and a scan may never disagree.
public sealed class UploadPlacementServiceTests : IDisposable
{
    private const string BooksRoot = "/library/Books";
    private const string ComicsRoot = "/library/Comics";

    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly FakeFileSystem _files = new FakeFileSystem();
    private readonly FakeLogService _log = new FakeLogService();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly LibraryData _books = new LibraryData { Name = "Books", RootPath = BooksRoot, Type = LibraryType.Books };
    private readonly LibraryData _comics = new LibraryData { Name = "Comics", RootPath = ComicsRoot, Type = LibraryType.Comics };
    private readonly UserData _ada = new UserData { Id = 1, Username = "ada" };
    private readonly UserData _bea = new UserData { Id = 2, Username = "bea" };
    private readonly FakeLiveHints _hints = new FakeLiveHints();
    private readonly FakeLookupQueue _lookups = new FakeLookupQueue();
    private readonly FlakyImports _imports;
    private readonly UploadService _uploads;
    private readonly UploadPlacementService _service;
    private readonly LibraryScanner _scanner;
    private int _salt;

    public UploadPlacementServiceTests()
    {
        LibraryRepository libraries = new LibraryRepository(_db.ConnectionManager);
        libraries.Add(_books);
        libraries.Add(_comics);
        _files.Directories.Add(BooksRoot);
        _files.Directories.Add(ComicsRoot);
        Sql("INSERT INTO app_user (id, username, password_hash, role, created_at) VALUES (1, 'ada', 'x', 'user', 0), (2, 'bea', 'x', 'user', 0)");
        ImportService imports = new ImportService(new ImportRepository(_db.ConnectionManager), _files, new FakeCoverService { NextCover = null }, new FakeCoverQueue());
        _imports = new FlakyImports(imports);
        _uploads = new UploadService(libraries, _files, _log, _time);
        _service = new UploadPlacementService(_uploads, libraries, new UploadRepository(_db.ConnectionManager), _imports, _files, _hints, _lookups, _log);
        _scanner = new LibraryScanner(_files, new ScanRepository(_db.ConnectionManager), imports, new ScanProblemLog(_log), _log, _time, new FakeLiveHints());
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // ---- Books ----

    [Fact]
    public void NewBook_TakesTheFilesOwnDetails_AndAnAuthorAndTitleFolder()
    {
        string opf = TestBooks.MinimalOpf.Replace("<dc:title>Test Book</dc:title>", @"<dc:title>Dune</dc:title>
            <dc:creator>Herbert, Frank</dc:creator><dc:creator>Frank Herbert</dc:creator>
            <dc:contributor xmlns:opf=""http://www.idpf.org/2007/opf"" opf:role=""ill"">John Schoenherr</dc:contributor>
            <meta name=""calibre:series"" content=""Dune Chronicles""/><meta name=""calibre:series_index"" content=""1""/>");

        UploadPreview preview = Preview(Upload(_books, "dune_final.epub", TestBooks.Epub(opf: opf).ToArray()));

        Assert.Equal(UploadPreviewStatus.Success, preview.Status);
        Assert.Equal(FileFormat.Epub, preview.Format);
        Assert.Equal("Dune", preview.Fields.Title);
        Assert.Equal(new[] { "Frank Herbert" }, preview.Fields.Authors);
        SeriesEdit series = Assert.Single(preview.Fields.Series);
        Assert.Equal("Dune Chronicles", series.Name);
        Assert.Equal(1.0, series.Position);
        Assert.Null(preview.Fields.Edition);

        UploadPlan plan = preview.Plan;
        Assert.Equal(UploadOutcome.Add, plan.Outcome);
        Assert.Equal("new-book", plan.Code);
        Assert.Equal("New book in Books", plan.Title);
        Assert.Null(plan.Detail);
        Assert.Equal("Frank Herbert/Dune/Dune.epub", plan.RelativePath);
        Assert.False(plan.NeedsEdition);
        Assert.Null(plan.BookId);
        Assert.Null(plan.ExistingBookId);
        Assert.Null(plan.ExistingEditionId);
        Assert.Equal("Standard", plan.EditionName);

        PlaceAndScan(_books, preview);
        Assert.Equal(new[] { "Dune: Standard [epub]" }, BookLayout());
    }

    [Fact]
    public void ABookWithNoAuthor_GetsNoAuthorFolder_AndATitleFromItsName()
    {
        UploadPreview preview = Preview(Upload(_books, "the_star.pdf", TestPdfs.Pdf(1)));

        Assert.Equal("the star", preview.Fields.Title);
        Assert.Empty(preview.Fields.Authors);
        Assert.Equal("new-book", preview.Plan.Code);
        Assert.Equal("the star/the star.pdf", preview.Plan.RelativePath);
    }

    [Fact]
    public void EditedFields_NameTheFolderAndFile()
    {
        string id = Upload(_books, "x.epub", Epub("Test Book", null));

        UploadPreview preview = Preview(id, Fields("  Dune: Part 1/2?  ", " Frank Herbert ", "frank herbert", "", "Brian Herbert"));

        Assert.Equal("Dune: Part 1/2?", preview.Fields.Title);
        Assert.Equal(new[] { "Frank Herbert", "Brian Herbert" }, preview.Fields.Authors);
        Assert.Equal("Frank Herbert/Dune Part 1 2/Dune Part 1 2.epub", preview.Plan.RelativePath);

        PlaceAndScan(_books, preview);
        // A scan reads the file's own title; Add (not this test) writes the typed one.
        Assert.Single(BookLayout());
    }

    [Fact]
    public void ATitleWithNothingUsableInIt_StillGetsAFolder()
    {
        UploadPreview preview = Preview(Upload(_books, "x.epub", Epub("Test Book", null)), Fields("???"));

        Assert.Equal("Untitled/Untitled.epub", preview.Plan.RelativePath);
        Assert.Equal(UploadOutcome.Add, preview.Plan.Outcome);
    }

    [Fact]
    public void NoTitle_IsAskedFor()
    {
        UploadPreview preview = Preview(Upload(_books, "x.epub", Epub("Test Book", null)), Fields("  "));

        Assert.Equal(UploadOutcome.Ask, preview.Plan.Outcome);
        Assert.Equal("needs-title", preview.Plan.Code);
        Assert.Equal("Give the book a title", preview.Plan.Title);
        Assert.Null(preview.Plan.RelativePath);
    }

    [Fact]
    public void AnotherFormat_GoesIntoTheBooksOwnFolder()
    {
        AddFile(_books, "Herbert, Frank/Dune (1965)/Dune (1965).epub", Epub("Dune", "Frank Herbert"));
        Scan(_books);
        long bookId = Number("SELECT id FROM book");
        long editionId = Number("SELECT id FROM edition");

        UploadPreview preview = Preview(Upload(_books, "dune.mobi", Mobi("dune", "FRANK HERBERT")));

        UploadPlan plan = preview.Plan;
        Assert.Equal(UploadOutcome.Add, plan.Outcome);
        Assert.Equal("another-format", plan.Code);
        Assert.Equal("Another format of Dune", plan.Title);
        Assert.Equal("Dune is in this library as an EPUB. This adds the MOBI.", plan.Detail);
        Assert.Equal("Herbert, Frank/Dune (1965)/Dune (1965).mobi", plan.RelativePath);
        Assert.Equal(bookId, plan.BookId);
        Assert.Equal("Dune", plan.BookTitle);
        Assert.Equal(editionId, plan.ExistingEditionId);
        Assert.Null(plan.ExistingBookId);
        Assert.False(plan.NeedsEdition);

        PlaceAndScan(_books, preview);
        Assert.Equal(new[] { "Dune: Standard [epub, mobi]" }, BookLayout());
        Assert.Equal(bookId, Number("SELECT id FROM book"));
    }

    [Fact]
    public void AFormatTheBookHas_NeedsAnEditionName_AndThenBecomesAnEdition()
    {
        AddFile(_books, "Frank Herbert/Dune/Dune.epub", Epub("Dune", "Frank Herbert"));
        AddFile(_books, "Frank Herbert/Dune/Dune.pdf", TestPdfs.Pdf(2, "Dune", "Frank Herbert"));
        Scan(_books);
        long bookId = Number("SELECT id FROM book");
        string id = Upload(_books, "dune-deluxe.epub", Epub("Dune", "Frank Herbert"));

        UploadPreview asked = Preview(id);

        Assert.Equal(UploadOutcome.Ask, asked.Plan.Outcome);
        Assert.Equal("needs-edition", asked.Plan.Code);
        Assert.Equal("Dune already has an EPUB", asked.Plan.Title);
        Assert.Equal("To keep both, give this one an edition name.", asked.Plan.Detail);
        Assert.True(asked.Plan.NeedsEdition);
        Assert.Equal(bookId, asked.Plan.BookId);
        Assert.Equal("Frank Herbert/Dune/Dune.epub", asked.Plan.RelativePath);

        UploadFields fields = Fields("Dune", "Frank Herbert");
        fields.Edition = " Illustrated ";
        UploadPreview named = Preview(id, fields);

        Assert.Equal("Illustrated", named.Fields.Edition);
        Assert.Equal(UploadOutcome.Add, named.Plan.Outcome);
        Assert.Equal("another-edition", named.Plan.Code);
        Assert.Equal("Another edition of Dune: Illustrated", named.Plan.Title);
        Assert.Equal("Frank Herbert/Dune/Dune - Illustrated.epub", named.Plan.RelativePath);
        Assert.Equal(bookId, named.Plan.ExistingBookId);
        Assert.Null(named.Plan.ExistingEditionId);
        Assert.Equal("Illustrated", named.Plan.EditionName);
        Assert.True(named.Plan.NeedsEdition);

        PlaceAndScan(_books, named);
        Assert.Equal(new[] { "Dune: Illustrated [epub]", "Dune: Standard [epub, pdf]" }, BookLayout());
    }

    [Fact]
    public void AnEditionThatsThere_TakesAnotherFormat_ButNotTheSameOneTwice()
    {
        AddFile(_books, "Dune/Dune.epub", Epub("Dune", null));
        AddFile(_books, "Dune/Dune - Illustrated.epub", Epub("Dune", null));
        Scan(_books);
        long illustrated = Number("SELECT id FROM edition WHERE name = 'Illustrated'");
        UploadFields fields = Fields("Dune");
        fields.Edition = "illustrated";

        UploadPreview pdf = Preview(Upload(_books, "dune.pdf", TestPdfs.Pdf(3, "Dune")), fields);

        Assert.Equal("another-format", pdf.Plan.Code);
        Assert.Equal("Another format of Dune", pdf.Plan.Title);
        Assert.Equal("The Illustrated edition of Dune is in this library as an EPUB. This adds the PDF.", pdf.Plan.Detail);
        Assert.Equal("Dune/Dune - illustrated.pdf", pdf.Plan.RelativePath);
        Assert.Equal(illustrated, pdf.Plan.ExistingEditionId);
        Assert.Equal("Illustrated", pdf.Plan.EditionName);
        PlaceAndScan(_books, pdf);
        Assert.Equal(new[] { "Dune: Illustrated [epub, pdf]", "Dune: Standard [epub]" }, BookLayout());

        UploadPreview epub = Preview(Upload(_books, "dune.epub", Epub("Dune", null)), fields);

        Assert.Equal(UploadOutcome.Ask, epub.Plan.Outcome);
        Assert.Equal("needs-edition", epub.Plan.Code);
        Assert.Equal("The Illustrated edition of Dune already has an EPUB", epub.Plan.Title);
        Assert.Equal("To keep both, give this one another edition name.", epub.Plan.Detail);
    }

    [Fact]
    public void ABookThatsALooseFile_CantTakeAnotherFormat_SoItsASeparateBook()
    {
        AddFile(_books, "Calibre/Clarke/The Star (12)/The Star - Arthur C. Clarke.epub", Epub("The Star", "Arthur C. Clarke"));
        Scan(_books);

        UploadPreview preview = Preview(Upload(_books, "the-star.pdf", TestPdfs.Pdf(1, "The Star", "Arthur C. Clarke")));

        UploadPlan plan = preview.Plan;
        Assert.Equal(UploadOutcome.Add, plan.Outcome);
        Assert.Equal("separate-book", plan.Code);
        Assert.Equal("A separate book", plan.Title);
        Assert.Equal("The Star is already in this library, but its file isn’t in a folder of its own, so this can’t be added to it as another format.", plan.Detail);
        Assert.Equal("Arthur C. Clarke/The Star/The Star.pdf", plan.RelativePath);
        Assert.Null(plan.BookId);
        Assert.Null(plan.ExistingBookId);

        PlaceAndScan(_books, preview);
        Assert.Equal(new[] { "The Star: Standard [epub]", "The Star: Standard [pdf]" }, BookLayout());
    }

    [Fact]
    public void ABookInItsOwnFolder_IsChosenOverALooseOneOfTheSameName()
    {
        AddFile(_books, "Loose/Dune.epub", Epub("Dune", "Frank Herbert"));
        AddFile(_books, "Frank Herbert/Dune/Dune.epub", Epub("Dune", "Frank Herbert"));
        Scan(_books);

        UploadPreview preview = Preview(Upload(_books, "dune.pdf", TestPdfs.Pdf(1, "Dune", "Frank Herbert")));

        Assert.Equal("another-format", preview.Plan.Code);
        Assert.Equal("Frank Herbert/Dune/Dune.pdf", preview.Plan.RelativePath);
    }

    [Fact]
    public void TheSameTitleByAnotherAuthor_IsAnotherBook()
    {
        AddFile(_books, "Frank Herbert/Dune/Dune.epub", Epub("Dune", "Frank Herbert"));
        AddFile(_books, "Anonymous/Anonymous.epub", Epub("Beowulf", null));
        Scan(_books);

        UploadPreview other = Preview(Upload(_books, "dune.pdf", TestPdfs.Pdf(1, "Dune", "Someone Else")));
        Assert.Equal("new-book", other.Plan.Code);
        Assert.Equal("Someone Else/Dune/Dune.pdf", other.Plan.RelativePath);

        UploadPreview nobody = Preview(Upload(_books, "dune.pdf", TestPdfs.Pdf(2, "Dune")));
        Assert.Equal("new-book", nobody.Plan.Code);
        Assert.Equal("Dune/Dune.pdf", nobody.Plan.RelativePath);

        UploadPreview written = Preview(Upload(_books, "beowulf.pdf", TestPdfs.Pdf(3, "Beowulf", "Seamus Heaney")));
        Assert.Equal("new-book", written.Plan.Code);
    }

    [Fact]
    public void OneSharedAuthor_IsEnough()
    {
        AddFile(_books, "Terry Pratchett/Good Omens/Good Omens.epub", Epub("Good Omens", "Terry Pratchett", "Neil Gaiman"));
        Scan(_books);

        UploadPreview preview = Preview(Upload(_books, "omens.pdf", TestPdfs.Pdf(1, "good omens", "Neil Gaiman")));

        Assert.Equal("another-format", preview.Plan.Code);
        Assert.Equal("Terry Pratchett/Good Omens/Good Omens.pdf", preview.Plan.RelativePath);
    }

    [Fact]
    public void TheFolderDecides_WhateverTheBookIsCalledNow()
    {
        AddFile(_books, "Dune/Dune.epub", Epub("Dune", null));
        Scan(_books);
        Sql("UPDATE book SET title = 'Dune (first edition)'");
        long bookId = Number("SELECT id FROM book");

        // No book is called Dune any more, but a file in Dune/ named Dune is that book's.
        UploadPreview preview = Preview(Upload(_books, "dune.pdf", TestPdfs.Pdf(1, "Dune")));

        Assert.Equal("another-format", preview.Plan.Code);
        Assert.Equal("Another format of Dune (first edition)", preview.Plan.Title);
        Assert.Equal("Dune/Dune.pdf", preview.Plan.RelativePath);
        Assert.Equal(bookId, preview.Plan.BookId);

        PlaceAndScan(_books, preview);
        Assert.Equal(new[] { "Dune (first edition): Standard [epub, pdf]" }, BookLayout());
    }

    [Fact]
    public void AFolderThatsThere_IsReused_WhateverItsCapitals()
    {
        AddFile(_books, "frank herbert/Children of Dune/Children of Dune.epub", Epub("Children of Dune", "Frank Herbert"));
        _files.Directories.Add(BooksRoot + "/frank herbert/DUNE");
        _files.Directories.Add(BooksRoot + "/.Frank Herbert");

        UploadPreview preview = Preview(Upload(_books, "dune.epub", Epub("Dune", "Frank Herbert")));

        Assert.Equal("frank herbert/DUNE/DUNE.epub", preview.Plan.RelativePath);
        Assert.Equal("new-book", preview.Plan.Code);
    }

    [Fact]
    public void TheFolderAsTyped_WinsOverOneThatDiffersInCapitals()
    {
        _files.Directories.Add(BooksRoot + "/FRANK HERBERT");
        _files.Directories.Add(BooksRoot + "/Frank Herbert");
        _files.Directories.Add(BooksRoot + "/frank herbert");

        UploadPreview preview = Preview(Upload(_books, "dune.epub", Epub("Dune", "Frank Herbert")));

        Assert.Equal("Frank Herbert/Dune/Dune.epub", preview.Plan.RelativePath);
    }

    [Fact]
    public void AFolderThatCantBeListed_IsNamedAsTyped()
    {
        _files.FailList = true;

        UploadPreview preview = Preview(Upload(_books, "dune.epub", Epub("Dune", "Frank Herbert")));

        Assert.Equal(UploadOutcome.Add, preview.Plan.Outcome);
        Assert.Equal("Frank Herbert/Dune/Dune.epub", preview.Plan.RelativePath);
    }

    [Fact]
    public void ANameTakenByAFileThatIsntABook_HoldsTheUploadBack()
    {
        // Not a book to Armaria (it can't be read), but it's there.
        AddFile(_books, "Dune/dune.EPUB", new byte[] { 1, 2, 3 });
        Scan(_books);
        string id = Upload(_books, "dune.epub", Epub("Dune", null));

        UploadPreview preview = Preview(id);

        Assert.Equal(UploadOutcome.Ask, preview.Plan.Outcome);
        Assert.Equal("name-taken", preview.Plan.Code);
        Assert.Equal("A file with that name is already there", preview.Plan.Title);
        Assert.Equal("Dune/Dune.epub is in the library’s folder, though not as one of its books. To add this one too, give it an edition name.", preview.Plan.Detail);
        Assert.True(preview.Plan.NeedsEdition);

        UploadFields fields = Fields("Dune");
        fields.Edition = "Second";
        Assert.Equal(UploadOutcome.Add, Preview(id, fields).Plan.Outcome);
    }

    [Fact]
    public void TheSameFile_IsAlreadyInTheLibrary()
    {
        byte[] dune = Epub("Dune", "Frank Herbert");
        AddFile(_books, "Frank Herbert/Dune/Dune.epub", dune);
        Scan(_books);

        UploadPreview preview = Preview(Upload(_books, "something-else.epub", dune));

        UploadPlan plan = preview.Plan;
        Assert.Equal(UploadOutcome.Stop, plan.Outcome);
        Assert.Equal("duplicate", plan.Code);
        Assert.Equal("Already in your library", plan.Title);
        Assert.Equal("This is the same file as Dune’s EPUB.", plan.Detail);
        Assert.Equal(Number("SELECT id FROM book"), plan.BookId);
        Assert.Equal("Dune", plan.BookTitle);
        Assert.Null(plan.RelativePath);
        // The fields are still the file's own.
        Assert.Equal("Dune", preview.Fields.Title);
    }

    [Fact]
    public void TheSameFile_InAnotherLibraryOrGoneMissing_DoesntCount()
    {
        byte[] comic = Cbz(null);
        AddFile(_comics, "One Piece/One Piece v01.cbz", comic);
        Scan(_comics);
        byte[] dune = Epub("Dune", null);
        AddFile(_books, "Dune/Dune.epub", dune);
        Scan(_books);
        _files.Files.Remove(BooksRoot + "/Dune/Dune.epub");
        AddFile(_books, "Other/Other.epub", Epub("Other", null));
        Scan(_books);

        // Missing isn't there: not a duplicate. Its book still has the format, though.
        UploadPlan missing = Preview(Upload(_books, "dune.epub", dune)).Plan;
        Assert.Equal("needs-edition", missing.Code);
        Assert.Equal("Dune already has an EPUB", missing.Title);
        Assert.Equal("That file is missing from the library’s folder right now. Put it back there, or give this one an edition name.", missing.Detail);
        _files.Directories.Add("/library/Comics2");
        LibraryData second = new LibraryData { Name = "Comics 2", RootPath = "/library/Comics2", Type = LibraryType.Comics };
        new LibraryRepository(_db.ConnectionManager).Add(second);
        Assert.Equal("new-series", Preview(Upload(second, "One Piece v01.cbz", comic)).Plan.Code);
    }

    [Fact]
    public void AFileWithDrm_CantBeAdded()
    {
        byte[] locked = TestBooks.Epub(new Dictionary<string, string> { ["META-INF/encryption.xml"] = TestBooks.EncryptionXml("http://ns.adobe.com/adept") }).ToArray();

        UploadPreview preview = Preview(Upload(_books, "B00B7NPRY8.epub", locked));

        Assert.Equal(UploadPreviewStatus.Success, preview.Status);
        Assert.Equal(UploadOutcome.Stop, preview.Plan.Outcome);
        Assert.Equal("cant-add", preview.Plan.Code);
        Assert.Equal("Can’t be added", preview.Plan.Title);
        Assert.Equal("This file has DRM, which Armaria can’t read.", preview.Plan.Detail);
        Assert.Null(preview.Plan.RelativePath);
    }

    [Fact]
    public void AFileThatIsntWhatItsNameSays_CantBeAdded()
    {
        UploadPreview junk = Preview(Upload(_books, "notes.epub", new byte[] { 1, 2, 3, 4 }));
        Assert.Equal("cant-add", junk.Plan.Code);
        Assert.Equal("Not an EPUB, MOBI, AZW3, PDF or CBZ file.", junk.Plan.Detail);
        Assert.Null(junk.Format);
        Assert.Equal("notes", junk.Fields.Title);

        UploadPreview comic = Preview(Upload(_books, "comic.epub", Cbz(null)));
        Assert.Equal("cant-add", comic.Plan.Code);
        Assert.Equal("Comic archives belong in a Comics library.", comic.Plan.Detail);

        UploadPreview book = Preview(Upload(_comics, "book.pdf", Epub("Dune", null)));
        Assert.Equal("cant-add", book.Plan.Code);
        Assert.Equal("Not a comic EPUB: the page 'OEBPS/c1.xhtml' has no picture. EPUB books belong in a Books library.", book.Plan.Detail);
    }

    [Fact]
    public void TheExtension_IsWhatTheFileReallyIs()
    {
        UploadPreview preview = Preview(Upload(_books, "dune.pdf", Epub("Dune", null)));

        Assert.Equal(FileFormat.Epub, preview.Format);
        Assert.Equal("Dune/Dune.epub", preview.Plan.RelativePath);
    }

    [Fact]
    public void AFileMeantForABook_UsesThatBooksNameAndFolder()
    {
        AddFile(_books, "Frank Herbert/Dune/Dune.epub", Epub("Dune", "Frank Herbert"));
        AddFile(_books, "Loose/Neuromancer.epub", Epub("Neuromancer", "William Gibson"));
        Scan(_books);
        long dune = Number("SELECT id FROM book WHERE title = 'Dune'");
        long neuromancer = Number("SELECT id FROM book WHERE title = 'Neuromancer'");

        // The file calls itself something else entirely.
        UploadPreview joined = Preview(Upload(_books, "scan.pdf", TestPdfs.Pdf(1, "Scanned document", "Nobody")), null, dune);

        Assert.Equal("Dune", joined.Fields.Title);
        Assert.Equal(new[] { "Frank Herbert" }, joined.Fields.Authors);
        Assert.Empty(joined.Fields.Series);
        Assert.Equal("another-format", joined.Plan.Code);
        Assert.Equal("Frank Herbert/Dune/Dune.pdf", joined.Plan.RelativePath);
        Assert.Equal(dune, joined.Plan.BookId);

        UploadPreview loose = Preview(Upload(_books, "scan.pdf", TestPdfs.Pdf(2, "Scanned document")), null, neuromancer);

        // A loose file can't be joined by another, and a second Neuromancer isn't what was asked for.
        Assert.Equal("Neuromancer", loose.Fields.Title);
        Assert.Equal(UploadOutcome.Stop, loose.Plan.Outcome);
        Assert.Equal("loose-book", loose.Plan.Code);
        Assert.Equal("Can’t be added to this book", loose.Plan.Title);
        Assert.Equal("Neuromancer can’t take another format or edition, because its file isn’t in a folder of its own. "
            + "Move the file to Loose/Neuromancer/Neuromancer.epub and scan the library; the book and your place in it are kept. "
            + "To add a file as a separate book, use Upload on the library’s page.", loose.Plan.Detail);
        Assert.Null(loose.Plan.BookId);
    }

    [Fact]
    public void CheckBook_SaysWhetherTheBookCanTakeAFile()
    {
        AddFile(_books, "Frank Herbert/Dune/Dune.epub", Epub("Dune", "Frank Herbert"));
        AddFile(_books, "Neuromancer.epub", Epub("Neuromancer", "William Gibson"));
        AddFile(_comics, "Rocket to the Moon.cbz", Cbz(null));
        Scan(_books);
        Scan(_comics);
        long dune = Number("SELECT id FROM book WHERE title = 'Dune'");
        long neuromancer = Number("SELECT id FROM book WHERE title = 'Neuromancer'");
        long rocket = Number($"SELECT id FROM book WHERE library_id = {_comics.Id}");

        UploadBookCheck own = _service.CheckBook(_ada, _books.Id, dune);
        UploadBookCheck loose = _service.CheckBook(_ada, _books.Id, neuromancer);
        // A loose comic is joined by its series and number, wherever its file is.
        UploadBookCheck comic = _service.CheckBook(_ada, _comics.Id, rocket);

        Assert.Equal((true, null), (own.Found, own.Problem));
        Assert.True(loose.Found);
        Assert.Contains("Move the file to Neuromancer/Neuromancer.epub and scan the library", loose.Problem);
        Assert.Equal((true, null), (comic.Found, comic.Problem));
        Assert.False(_service.CheckBook(_ada, _comics.Id, dune).Found);
        Assert.False(_service.CheckBook(_ada, _books.Id, 999).Found);
        Assert.False(_service.CheckBook(_ada, 999, dune).Found);
    }

    [Fact]
    public void AFileMeantForAComic_ThatItsOwnDetailsMakeADifferentBook_IsStopped()
    {
        AddFile(_comics, "Berserk/Berserk.pdf", TestPdfs.Pdf(1));
        Scan(_comics);
        long special = Number("SELECT id FROM book");

        // Named like the Special's file, but its ComicInfo gives it a number: volume 3 to any scan.
        UploadPreview preview = Preview(Upload(_comics, "x.cbz", Cbz("<Series>Berserk</Series><Volume>3</Volume>")), null, special);

        Assert.Equal(UploadOutcome.Stop, preview.Plan.Outcome);
        Assert.Equal("another-book", preview.Plan.Code);
        Assert.Equal("Can’t be added to this book", preview.Plan.Title);
        Assert.Equal("Armaria’s naming rules would make this file a different book, not part of Berserk. "
            + "To add it that way, use Upload on the library’s page.", preview.Plan.Detail);
    }

    [Fact]
    public void ABookThatIsntInThisLibrary_IsNotFound()
    {
        AddFile(_comics, "One Piece/One Piece v01.cbz", Cbz(null));
        Scan(_comics);
        long comic = Number("SELECT id FROM book");
        string id = Upload(_books, "dune.epub", Epub("Dune", null));

        Assert.Equal(UploadPreviewStatus.BookNotFound, Preview(id, null, comic).Status);
        Assert.Equal(UploadPreviewStatus.BookNotFound, Preview(id, null, 999).Status);
    }

    // ---- The upload itself ----

    [Fact]
    public async System.Threading.Tasks.Task AnUploadThatHasntFullyArrived_CantBePreviewed()
    {
        byte[] dune = Epub("Dune", null);
        string id = _uploads.Start(_ada, 1, _books.Id, "dune.epub", dune.Length).Upload.Id;
        await _uploads.Append(_ada, id, 0, new MemoryStream(dune, 0, 10), Cancel);

        Assert.Equal(UploadPreviewStatus.Incomplete, _service.Preview(_ada, id, null, null).Status);
    }

    [Fact]
    public void AnUpload_IsOnlyItsOwnUsers()
    {
        string id = Upload(_comics, "One Piece v01.cbz", Cbz(null));
        Assert.Equal(UploadPreviewStatus.Success, _service.Preview(_ada, id, null, null).Status);

        Assert.Equal(UploadPreviewStatus.NotFound, _service.Preview(_bea, id, null, null).Status);
        Assert.Null(_service.GetCover(_bea, id));
        Assert.Equal(UploadPreviewStatus.NotFound, _service.Preview(_ada, "nope", null, null).Status);
    }

    [Fact]
    public void FieldsThatAreTooLong_AreRefused()
    {
        string id = Upload(_books, "dune.epub", Epub("Dune", null));

        Assert.Equal(UploadPreviewStatus.InvalidFields, Preview(id, Fields(new string('a', 501))).Status);
        Assert.Equal(UploadPreviewStatus.InvalidFields, Preview(id, Fields("Dune", new string('a', 201))).Status);
        Assert.Equal(UploadPreviewStatus.InvalidFields, Preview(id, Fields("Dune", Enumerable.Repeat("a", 51).ToArray())).Status);
        UploadFields number = Fields("Dune");
        number.Number = "12345678901";
        Assert.Equal(UploadPreviewStatus.InvalidFields, Preview(id, number).Status);
        Assert.Equal(UploadPreviewStatus.Success, Preview(id, Fields(new string('a', 500), new string('a', 200))).Status);
    }

    [Fact]
    public void TheFile_IsReadOnce_AndItsCoverMadeSmall()
    {
        string id = Upload(_comics, "One Piece v01.cbz", Cbz(null, 900, 1350));
        Assert.Null(_service.GetCover(_ada, id));

        UploadPreview first = Preview(id);

        UploadCover cover = _service.GetCover(_ada, id);
        Assert.Equal(300, cover.Width);
        Assert.Equal(450, cover.Height);
        Assert.Equal(new byte[] { 0xFF, 0xD8 }, cover.Jpeg.Take(2));
        Assert.Same(cover, first.Upload.Cover);

        // Nothing is read again: the staged file can even be gone.
        string staged = first.Upload.Path;
        byte[] bytes = _files.Files[staged];
        _files.Files[staged] = new byte[] { 1 };
        UploadFields fields = new UploadFields { ComicSeries = "One Piece", Kind = UploadComicKind.Volume, Number = "2" };
        Assert.Equal("One Piece/One Piece v02.cbz", Preview(id, fields).Plan.RelativePath);
        _files.Files[staged] = bytes;
    }

    [Fact]
    public void AStagedFileThatsGone_EndsTheUpload()
    {
        string id = Upload(_books, "dune.epub", Epub("Dune", null));
        _files.Files.Clear();

        Assert.Equal(UploadPreviewStatus.NotFound, _service.Preview(_ada, id, null, null).Status);
        Assert.Null(_uploads.Get(_ada, id));
    }

    // ---- Comics ----

    [Fact]
    public void AComicNamedByTheRules_NeedsNothingTyped()
    {
        UploadPreview preview = Preview(Upload(_comics, "One_Piece v03.cbz", Cbz(null)));

        Assert.Equal("One Piece", preview.Fields.ComicSeries);
        Assert.Equal(UploadComicKind.Volume, preview.Fields.Kind);
        Assert.Equal("3", preview.Fields.Number);
        Assert.Null(preview.Fields.Edition);

        UploadPlan plan = preview.Plan;
        Assert.Equal(UploadOutcome.Add, plan.Outcome);
        Assert.Equal("new-series", plan.Code);
        Assert.Equal("New series: One Piece, volume 3", plan.Title);
        Assert.Equal("One Piece/One Piece v03.cbz", plan.RelativePath);
        Assert.Equal("One Piece", plan.Comic.SeriesName);
        Assert.Equal("Standard", plan.Comic.SeriesEditionName);
        Assert.Equal(3.0, plan.Comic.VolumeNumber);
        Assert.Equal(VolumeKind.Volume, plan.Comic.VolumeKind);
        Assert.Null(plan.Comic.ChapterNumber);
        Assert.Equal("Standard", plan.EditionName);

        PlaceAndScan(_comics, preview);
        Assert.Equal(new[] { "One Piece/Standard v3 volume: Standard [cbz]" }, ComicLayout());
    }

    [Theory]
    [InlineData("One Piece ch012.cbz", UploadComicKind.Chapter, "12", "New series: One Piece, chapter 12", "One Piece/One Piece ch012.cbz", "One Piece/Standard ch12: Standard [cbz]")]
    [InlineData("One Piece #005.cbz", UploadComicKind.Issue, "5", "New series: One Piece, issue 5", "One Piece/One Piece #005.cbz", "One Piece/Standard #5 issue: Standard [cbz]")]
    [InlineData("One Piece v10.5.cbz", UploadComicKind.Volume, "10.5", "New series: One Piece, volume 10.5", "One Piece/One Piece v10.5.cbz", "One Piece/Standard v10.5 volume: Standard [cbz]")]
    [InlineData("One Piece v01 ch003.cbz", UploadComicKind.Chapter, "3", "New series: One Piece, chapter 3", "One Piece/One Piece ch003.cbz", "One Piece/Standard ch3: Standard [cbz]")]
    [InlineData("One Piece v100 - Color.cbz", UploadComicKind.Volume, "100", "New series: One Piece, volume 100", "One Piece/One Piece v100 - Color.cbz", "One Piece/Standard v100 volume: Color [cbz]")]
    public void TheNumberInAComicsName_IsReadByTheScannersRules(string fileName, UploadComicKind kind, string number, string title, string path, string layout)
    {
        UploadPreview preview = Preview(Upload(_comics, fileName, Cbz(null)));

        Assert.Equal(kind, preview.Fields.Kind);
        Assert.Equal(number, preview.Fields.Number);
        Assert.Equal(title, preview.Plan.Title);
        Assert.Equal(path, preview.Plan.RelativePath);
        PlaceAndScan(_comics, preview);
        Assert.Equal(new[] { layout }, ComicLayout());
    }

    [Fact]
    public void AComicWithNothingUsefulInItsName_IsAOneShot_UntilItsCorrected()
    {
        string id = Upload(_comics, "onepiece_3_final.cbz", Cbz(null));

        UploadPreview asIs = Preview(id);

        Assert.Equal("onepiece 3 final", asIs.Fields.ComicSeries);
        Assert.Equal(UploadComicKind.None, asIs.Fields.Kind);
        Assert.Equal("", asIs.Fields.Number);
        Assert.Equal(UploadOutcome.Add, asIs.Plan.Outcome);
        Assert.Equal("one-shot", asIs.Plan.Code);
        Assert.Equal("A one-shot: onepiece 3 final", asIs.Plan.Title);
        Assert.Equal("onepiece 3 final/onepiece 3 final.cbz", asIs.Plan.RelativePath);
        Assert.Null(asIs.Plan.Comic.VolumeNumber);
        Assert.Null(asIs.Plan.Comic.ChapterNumber);

        UploadPreview corrected = Preview(id, new UploadFields { ComicSeries = " One Piece ", Kind = UploadComicKind.Volume, Number = "03" });

        Assert.Equal("One Piece", corrected.Fields.ComicSeries);
        Assert.Equal("New series: One Piece, volume 3", corrected.Plan.Title);
        Assert.Equal("One Piece/One Piece v03.cbz", corrected.Plan.RelativePath);
        PlaceAndScan(_comics, corrected);
        Assert.Equal(new[] { "One Piece/Standard v3 volume: Standard [cbz]" }, ComicLayout());
    }

    [Fact]
    public void ComicInfo_FillsInWhatTheNameDoesntSay()
    {
        UploadPreview volume = Preview(Upload(_comics, "scan0001.cbz", Cbz("<Series>Berserk</Series><Volume>2</Volume>")));
        Assert.Equal("Berserk", volume.Fields.ComicSeries);
        Assert.Equal(UploadComicKind.Volume, volume.Fields.Kind);
        Assert.Equal("2", volume.Fields.Number);
        Assert.Equal("Berserk/Berserk v02.cbz", volume.Plan.RelativePath);

        UploadPreview both = Preview(Upload(_comics, "scan0002.cbz", Cbz("<Series>Batman</Series><Volume>2011</Volume><Number>7</Number>")));
        Assert.Equal("Batman", both.Fields.ComicSeries);
        Assert.Equal(UploadComicKind.Chapter, both.Fields.Kind);
        Assert.Equal("7", both.Fields.Number);
        Assert.Equal("Batman/Batman ch007.cbz", both.Plan.RelativePath);

        // The same number twice is a volume that was tagged both ways.
        UploadPreview same = Preview(Upload(_comics, "scan0003.cbz", Cbz("<Series>Harbor Lights</Series><Volume>4</Volume><Number>4</Number>")));
        Assert.Equal(UploadComicKind.Volume, same.Fields.Kind);
        Assert.Equal("4", same.Fields.Number);
        Assert.Equal("Harbor Lights/Harbor Lights v04.cbz", same.Plan.RelativePath);

        // The name's own number comes first, as in a scan.
        UploadPreview named = Preview(Upload(_comics, "Batman #012.cbz", Cbz("<Series>Batman (2011)</Series><Number>7</Number>")));
        Assert.Equal("Batman (2011)", named.Fields.ComicSeries);
        Assert.Equal(UploadComicKind.Issue, named.Fields.Kind);
        Assert.Equal("12", named.Fields.Number);
    }

    [Fact]
    public void ASeriesThatsThere_IsMatchedWhateverItsCapitals_AndItsFolderReused()
    {
        AddFile(_comics, "One_Piece/One_Piece v01.cbz", Cbz(null));
        Scan(_comics);

        UploadPreview preview = Preview(Upload(_comics, "x.cbz", Cbz(null)),
            new UploadFields { ComicSeries = "one piece", Kind = UploadComicKind.Volume, Number = "3" });

        Assert.Equal("new-in-series", preview.Plan.Code);
        Assert.Equal("Volume 3 of One Piece", preview.Plan.Title);
        Assert.Equal("One_Piece/One_Piece v03.cbz", preview.Plan.RelativePath);
        Assert.Null(preview.Plan.BookId);

        PlaceAndScan(_comics, preview);
        Assert.Equal(new[] { "One Piece/Standard v1 volume: Standard [cbz]", "One Piece/Standard v3 volume: Standard [cbz]" }, ComicLayout());
    }

    [Fact]
    public void AVolumeThatsThere_TakesAnotherFormat_OrAnEdition()
    {
        AddFile(_comics, "One Piece/Vol 03/One Piece v03.cbz", Cbz(null));
        Scan(_comics);
        long bookId = Number("SELECT id FROM book");
        long editionId = Number("SELECT id FROM edition");
        UploadFields volume3 = new UploadFields { ComicSeries = "One Piece", Kind = UploadComicKind.Volume, Number = "3" };

        UploadPreview pdf = Preview(Upload(_comics, "op3.pdf", TestPdfs.Pdf(4)), volume3);

        Assert.Equal("another-format", pdf.Plan.Code);
        Assert.Equal("Another format of One Piece volume 3", pdf.Plan.Title);
        Assert.Equal("One Piece volume 3 is in this library as a CBZ. This adds the PDF.", pdf.Plan.Detail);
        Assert.Equal("One Piece/One Piece v03.pdf", pdf.Plan.RelativePath);
        Assert.Equal(bookId, pdf.Plan.BookId);
        Assert.Equal(editionId, pdf.Plan.ExistingEditionId);
        Assert.Null(pdf.Plan.Comic);
        PlaceAndScan(_comics, pdf);
        Assert.Equal(new[] { "One Piece/Standard v3 volume: Standard [cbz, pdf]" }, ComicLayout());

        string id = Upload(_comics, "op3-color.cbz", Cbz(null));
        UploadPreview asked = Preview(id, volume3);

        Assert.Equal(UploadOutcome.Ask, asked.Plan.Outcome);
        Assert.Equal("needs-edition", asked.Plan.Code);
        Assert.Equal("One Piece volume 3 already has a CBZ", asked.Plan.Title);
        Assert.True(asked.Plan.NeedsEdition);

        volume3.Edition = "Color";
        UploadPreview color = Preview(id, volume3);

        Assert.Equal("another-edition", color.Plan.Code);
        Assert.Equal("Another edition of One Piece volume 3: Color", color.Plan.Title);
        Assert.Equal("One Piece/One Piece v03 - Color.cbz", color.Plan.RelativePath);
        Assert.Equal(bookId, color.Plan.ExistingBookId);
        Assert.Equal("Color", color.Plan.EditionName);
        PlaceAndScan(_comics, color);
        Assert.Equal(new[] { "One Piece/Standard v3 volume: Color [cbz]", "One Piece/Standard v3 volume: Standard [cbz, pdf]" }, ComicLayout());
    }

    [Fact]
    public void WithoutANumber_ItsASpecialInASeriesThatsThere()
    {
        AddFile(_comics, "Berserk/Berserk v01.cbz", Cbz(null));
        Scan(_comics);
        string id = Upload(_comics, "prototype.cbz", Cbz(null));
        UploadFields special = new UploadFields { ComicSeries = "berserk", Kind = UploadComicKind.None, Number = "7", Edition = "Color" };

        UploadPreview preview = Preview(id, special);

        Assert.Equal("", preview.Fields.Number);
        Assert.Equal(UploadOutcome.Add, preview.Plan.Outcome);
        Assert.Equal("special", preview.Plan.Code);
        Assert.Equal("A Special in Berserk", preview.Plan.Title);
        // An edition has nowhere to go in a name without a number.
        Assert.Equal("Berserk/Berserk.cbz", preview.Plan.RelativePath);
        Assert.False(preview.Plan.NeedsEdition);

        PlaceAndScan(_comics, preview);
        Assert.Equal(new[] { "Berserk/Standard Special: Standard [cbz]", "Berserk/Standard v1 volume: Standard [cbz]" }, ComicLayout());

        // A second one would have the same name; another format of it joins it.
        UploadPreview again = Preview(Upload(_comics, "another.cbz", Cbz(null)), special);
        Assert.Equal(UploadOutcome.Ask, again.Plan.Outcome);
        Assert.Equal("needs-edition", again.Plan.Code);
        Assert.Equal("Give this one a number, or cancel.", again.Plan.Detail);
        Assert.False(again.Plan.NeedsEdition);

        UploadPreview pdf = Preview(Upload(_comics, "prototype.pdf", TestPdfs.Pdf(2)), special);
        Assert.Equal("another-format", pdf.Plan.Code);
        PlaceAndScan(_comics, pdf);
        Assert.Equal(new[] { "Berserk/Standard Special: Standard [cbz, pdf]", "Berserk/Standard v1 volume: Standard [cbz]" }, ComicLayout());
    }

    [Fact]
    public void AComicsOwnNumber_StillCounts_WhenNoneIsChosen()
    {
        string id = Upload(_comics, "scan.cbz", Cbz("<Series>Berserk</Series><Number>7</Number>"));

        UploadPreview preview = Preview(id, new UploadFields { ComicSeries = "Berserk", Kind = UploadComicKind.None });

        // A scan reads ComicInfo for a file with no number in its name, so the line says so.
        Assert.Equal("Berserk/Berserk.cbz", preview.Plan.RelativePath);
        Assert.Equal("New series: Berserk, chapter 7", preview.Plan.Title);
        Assert.Equal("The number comes from the file’s own details.", preview.Plan.Detail);
        Assert.Equal(7.0, preview.Plan.Comic.ChapterNumber);

        PlaceAndScan(_comics, preview);
        Assert.Equal(new[] { "Berserk/Standard ch7: Standard [cbz]" }, ComicLayout());
    }

    [Fact]
    public void AComic_AsksForWhatsMissing()
    {
        string id = Upload(_comics, "x.cbz", Cbz(null));

        UploadPreview noSeries = Preview(id, new UploadFields { ComicSeries = " ", Kind = UploadComicKind.Volume, Number = "1" });
        Assert.Equal(UploadOutcome.Ask, noSeries.Plan.Outcome);
        Assert.Equal("needs-series", noSeries.Plan.Code);
        Assert.Equal("Give the series a name", noSeries.Plan.Title);

        Assert.Equal("needs-series", Preview(id, new UploadFields { ComicSeries = "???", Kind = UploadComicKind.None }).Plan.Code);

        UploadPreview noNumber = Preview(id, new UploadFields { ComicSeries = "One Piece", Kind = UploadComicKind.Chapter, Number = "" });
        Assert.Equal("needs-number", noNumber.Plan.Code);
        Assert.Equal("Give the chapter a number", noNumber.Plan.Title);
        Assert.Equal("Or choose None for a one-shot or a Special.", noNumber.Plan.Detail);
        Assert.Null(noNumber.Plan.RelativePath);

        Assert.Equal("needs-number", Preview(id, new UploadFields { ComicSeries = "One Piece", Kind = UploadComicKind.Issue, Number = "three" }).Plan.Code);
    }

    [Fact]
    public void ANameTheRulesWouldReadDifferently_IsRefused()
    {
        string id = Upload(_comics, "x.cbz", Cbz(null));

        // "X v01 - Y v03" reads as volume 1 of X, edition "Y v03".
        UploadPreview volume = Preview(id, new UploadFields { ComicSeries = "X v01 - Y", Kind = UploadComicKind.Volume, Number = "3" });
        Assert.Equal(UploadOutcome.Ask, volume.Plan.Outcome);
        Assert.Equal("name-unusable", volume.Plan.Code);

        // "Chapter 5" as a whole name reads as chapter 5.
        UploadPreview none = Preview(id, new UploadFields { ComicSeries = "Chapter 5", Kind = UploadComicKind.None });
        Assert.Equal("name-unusable", none.Plan.Code);

        UploadPreview fine = Preview(id, new UploadFields { ComicSeries = "Batman - Year One", Kind = UploadComicKind.Issue, Number = "1", Edition = "Black - White" });
        Assert.Equal(UploadOutcome.Add, fine.Plan.Outcome);
        Assert.Equal("Batman - Year One/Batman - Year One #001 - Black - White.cbz", fine.Plan.RelativePath);
    }

    [Fact]
    public void AFileMeantForAComic_GoesBesideItsFile_NamedLikeIt()
    {
        AddFile(_comics, "Berserk/Deluxe/Vol 01/Berserk v01 ch003.cbz", Cbz(null));
        AddFile(_comics, "Berserk/Berserk - Prototype.cbz", Cbz(null));
        AddFile(_comics, "Watchmen.cbz", Cbz(null));
        Scan(_comics);
        long chapter = Number("SELECT id FROM book WHERE chapter_number = 3");
        long special = Number("SELECT b.id FROM book b JOIN series_edition se ON se.id = b.series_edition_id JOIN series s ON s.id = se.series_id WHERE s.name = 'Berserk' AND b.chapter_number IS NULL");
        long loose = Number("SELECT b.id FROM book b JOIN series_edition se ON se.id = b.series_edition_id JOIN series s ON s.id = se.series_id WHERE s.name = 'Watchmen'");

        UploadPreview deluxe = Preview(Upload(_comics, "scan.pdf", TestPdfs.Pdf(1)), null, chapter);
        Assert.Equal("Berserk/Deluxe/Vol 01/Berserk v01 ch003.pdf", deluxe.Plan.RelativePath);
        Assert.Equal("another-format", deluxe.Plan.Code);
        Assert.Equal("Another format of Berserk volume 1, chapter 3", deluxe.Plan.Title);
        Assert.Equal(chapter, deluxe.Plan.BookId);
        Assert.Equal("Berserk", deluxe.Fields.ComicSeries);
        Assert.Equal(UploadComicKind.Chapter, deluxe.Fields.Kind);
        Assert.Equal("3", deluxe.Fields.Number);
        PlaceAndScan(_comics, deluxe);

        UploadPreview prototype = Preview(Upload(_comics, "scan.pdf", TestPdfs.Pdf(2)), null, special);
        Assert.Equal("Berserk/Berserk - Prototype.pdf", prototype.Plan.RelativePath);
        Assert.Equal("another-format", prototype.Plan.Code);
        Assert.Equal(special, prototype.Plan.BookId);
        PlaceAndScan(_comics, prototype);

        // Its file is loose, with no folder to go beside it in: the series' folder is made,
        // where a scan joins the two by series and name.
        UploadPreview watchmen = Preview(Upload(_comics, "scan.pdf", TestPdfs.Pdf(3)), null, loose);
        Assert.Equal("Watchmen/Watchmen.pdf", watchmen.Plan.RelativePath);
        Assert.Equal("Watchmen", watchmen.Fields.ComicSeries);
        Assert.Equal("another-format", watchmen.Plan.Code);
        Assert.Equal(loose, watchmen.Plan.BookId);
        PlaceAndScan(_comics, watchmen);

        Assert.Equal(new[]
        {
            "Berserk/Deluxe v1 volume ch3: Standard [cbz, pdf]",
            "Berserk/Standard Special: Standard [cbz, pdf]",
            "Watchmen/Standard Special: Standard [cbz, pdf]",
        }, ComicLayout());
    }

    // ---- Add ----

    [Fact]
    public void Add_ANewBook_MovesTheFile_AndTakesItInWithWhatWasTyped()
    {
        string opf = TestBooks.MinimalOpf.Replace("<dc:title>Test Book</dc:title>", @"<dc:title>Dune (retail)</dc:title>
            <dc:creator xmlns:opf=""http://www.idpf.org/2007/opf"" opf:file-as=""Herbert, Frank Patrick"">Frank Herbert</dc:creator>
            <dc:creator>Somebody Wrong</dc:creator>
            <dc:contributor xmlns:opf=""http://www.idpf.org/2007/opf"" opf:role=""ill"">John Schoenherr</dc:contributor>
            <dc:identifier xmlns:opf=""http://www.idpf.org/2007/opf"" opf:scheme=""ISBN"">9780441172719</dc:identifier>
            <meta name=""calibre:series"" content=""Wrong Series""/><meta name=""calibre:series_index"" content=""9""/>");
        byte[] bytes = TestBooks.Epub(opf: opf).ToArray();
        string id = Upload(_books, "dune_retail.epub", bytes);
        string staged = Preview(id).Upload.Path;
        UploadFields fields = Fields("Dune", "frank herbert", "Brian Herbert");
        fields.Series.Add(new SeriesEdit { Name = "Dune Chronicles", Position = 1 });

        UploadAddResult added = _service.Add(_ada, id, null, fields);

        Assert.Equal(UploadAddStatus.Added, added.Status);
        Assert.Equal("Dune", added.Title);
        Assert.Equal("frank herbert/Dune/Dune.epub", added.RelativePath);
        Assert.Equal(Number("SELECT id FROM book"), added.BookId);
        Assert.Equal(Number("SELECT id FROM edition"), added.EditionId);
        // Moved, not copied; and the upload is over.
        Assert.Equal(bytes, _files.Files[BooksRoot + "/frank herbert/Dune/Dune.epub"]);
        Assert.False(_files.Files.ContainsKey(staged));
        Assert.Null(_uploads.Get(_ada, id));

        // The typed title, authors and series; the file's other contributors and details.
        Assert.Equal(new[] { "Dune|Dune" }, Strings("SELECT title || '|' || sort_title FROM book"));
        Assert.Equal(new[] { "frank herbert|Herbert, Frank Patrick|aut", "Brian Herbert|Herbert, Brian|aut", "John Schoenherr|Schoenherr, John|ill" },
            Strings("SELECT p.name || '|' || p.sort_name || '|' || c.role FROM book_contributor c JOIN person p ON p.id = c.person_id ORDER BY c.ordinal"));
        Assert.Equal(new[] { "Dune Chronicles|1.0" }, Strings("SELECT s.name || '|' || bs.position FROM book_series bs JOIN series s ON s.id = bs.series_id"));
        Assert.Equal(new[] { "Standard|9780441172719|pending" }, Strings("SELECT name || '|' || isbn || '|' || lookup_state FROM edition"));
        Assert.Equal(new[] { $"frank herbert/Dune/Dune.epub|1|{bytes.Length}" },
            Strings("SELECT relative_path || '|' || uploaded_by_user_id || '|' || size_bytes FROM stored_file"));

        Assert.Equal(new[] { added.BookId }, _hints.Added);
        Assert.Empty(_hints.Updated);
        Assert.Equal(1, _lookups.Wakes);
        Assert.Contains(_log.Entries, e => e.Message == "ada uploaded \"Dune\" (EPUB, 1 KB) to Books, saved as frank herbert/Dune/Dune.epub");

        AssertAScanChangesNothing(_books);
        Assert.Equal(new[] { "Dune: Standard [epub]" }, BookLayout());
        Assert.Equal(1, Number("SELECT uploaded_by_user_id FROM stored_file"));
    }

    [Fact]
    public void Add_WithNothingTyped_TakesTheFilesOwnDetails()
    {
        string id = Upload(_books, "dune.epub", Epub("Dune", "Herbert, Frank"));

        UploadAddResult added = _service.Add(_ada, id, null, null);

        Assert.Equal(UploadAddStatus.Added, added.Status);
        Assert.Equal("Frank Herbert/Dune/Dune.epub", added.RelativePath);
        Assert.Equal(new[] { "Frank Herbert|Herbert, Frank" }, Strings("SELECT p.name || '|' || p.sort_name FROM book_contributor c JOIN person p ON p.id = c.person_id"));
        AssertAScanChangesNothing(_books);
    }

    [Fact]
    public void Add_AnotherFormat_JoinsTheBook_AndLeavesItsDetailsAlone()
    {
        AddFile(_books, "Frank Herbert/Dune/Dune.epub", Epub("Dune", "Frank Herbert"));
        Scan(_books);
        long bookId = Number("SELECT id FROM book");
        long editionId = Number("SELECT id FROM edition");
        byte[] mobi = Mobi("DUNE", "Frank Herbert");
        string id = Upload(_books, "dune.mobi", mobi);
        UploadFields fields = Fields("dune", "Frank Herbert", "Someone Extra");
        fields.Series.Add(new SeriesEdit { Name = "Ignored", Position = 2 });

        UploadAddResult added = _service.Add(_ada, id, null, fields);

        Assert.Equal(UploadAddStatus.Added, added.Status);
        Assert.Equal((bookId, editionId, "Dune", "Frank Herbert/Dune/Dune.mobi"), (added.BookId, added.EditionId, added.Title, added.RelativePath));
        Assert.Equal(mobi, _files.Files[BooksRoot + "/Frank Herbert/Dune/Dune.mobi"]);
        Assert.Equal(new[] { "Dune: Standard [epub, mobi]" }, BookLayout());
        Assert.Equal(new[] { "Frank Herbert" }, Strings("SELECT name FROM person"));
        Assert.Empty(Strings("SELECT name FROM series"));
        Assert.Equal(new[] { "", "1" }, Strings("SELECT COALESCE(uploaded_by_user_id, '') FROM stored_file ORDER BY id"));
        Assert.Equal(new[] { bookId }, _hints.Updated);
        Assert.Empty(_hints.Added);
        Assert.Contains(_log.Entries, e => e.Message.StartsWith("ada uploaded \"Dune\" (MOBI, ", StringComparison.Ordinal));

        AssertAScanChangesNothing(_books);
        Assert.Equal(new[] { "Dune: Standard [epub, mobi]" }, BookLayout());
    }

    [Fact]
    public void Add_AnotherEdition_AndABookBesideALooseOne()
    {
        AddFile(_books, "Dune/Dune.epub", Epub("Dune", null));
        AddFile(_books, "Loose/The Star.epub", Epub("The Star", null));
        Scan(_books);
        UploadFields edition = Fields("Dune");
        edition.Edition = "Illustrated";

        UploadAddResult illustrated = _service.Add(_ada, Upload(_books, "dune2.epub", Epub("Dune", null)), null, edition);
        UploadAddResult star = _service.Add(_ada, Upload(_books, "star.pdf", TestPdfs.Pdf(1, "The Star")), null, null);

        Assert.Equal(UploadAddStatus.Added, illustrated.Status);
        Assert.Equal("Dune/Dune - Illustrated.epub", illustrated.RelativePath);
        Assert.Equal(UploadAddStatus.Added, star.Status);
        Assert.Equal("The Star/The Star.pdf", star.RelativePath);
        string[] layout = { "Dune: Illustrated [epub]", "Dune: Standard [epub]", "The Star: Standard [epub]", "The Star: Standard [pdf]" };
        Assert.Equal(layout, BookLayout());
        AssertAScanChangesNothing(_books);
        Assert.Equal(layout, BookLayout());
    }

    [Fact]
    public void Add_AFileMeantForALooseBook_IsRefused_AndNothingIsMade()
    {
        AddFile(_books, "Loose/Neuromancer.epub", Epub("Neuromancer", "William Gibson"));
        Scan(_books);
        long bookId = Number("SELECT id FROM book");
        string id = Upload(_books, "scan.pdf", TestPdfs.Pdf(1, "Scanned document"));
        List<string> before = _files.Files.Keys.OrderBy(path => path, StringComparer.Ordinal).ToList();

        UploadAddResult added = _service.Add(_ada, id, bookId, null);

        Assert.Equal(UploadAddStatus.NotAddable, added.Status);
        Assert.Equal("loose-book", added.Preview.Plan.Code);
        Assert.Equal(before, _files.Files.Keys.OrderBy(path => path, StringComparer.Ordinal).ToList());
        Assert.Equal(new[] { "Neuromancer: Standard [epub]" }, BookLayout());
        // Still uploaded: without the book, it's a book of its own.
        Assert.Equal("new-book", Preview(id).Plan.Code);
    }

    [Fact]
    public void Add_AFileMeantForABook_JoinsIt()
    {
        AddFile(_books, "Frank Herbert/Dune/Dune.epub", Epub("Dune", "Frank Herbert"));
        Scan(_books);
        long bookId = Number("SELECT id FROM book");

        UploadAddResult added = _service.Add(_ada, Upload(_books, "scan.pdf", TestPdfs.Pdf(1, "Scanned document", "Nobody")), bookId, null);

        Assert.Equal(UploadAddStatus.Added, added.Status);
        Assert.Equal(bookId, added.BookId);
        Assert.Equal("Dune", added.Title);
        Assert.Equal(new[] { "Dune: Standard [epub, pdf]" }, BookLayout());
        AssertAScanChangesNothing(_books);
    }

    [Fact]
    public void Add_AComic_IsPlacedInItsSeries()
    {
        AddFile(_comics, "One Piece/One Piece v01.cbz", Cbz(null));
        Scan(_comics);
        byte[] volume = Cbz("<Title>Romance Dawn</Title>");

        UploadAddResult three = _service.Add(_ada, Upload(_comics, "one piece v03.cbz", volume), null, null);
        UploadAddResult pdf = _service.Add(_ada, Upload(_comics, "x.pdf", TestPdfs.Pdf(3)), null,
            new UploadFields { ComicSeries = "One Piece", Kind = UploadComicKind.Volume, Number = "3" });
        UploadAddResult color = _service.Add(_ada, Upload(_comics, "x.cbz", Cbz(null)), null,
            new UploadFields { ComicSeries = "One Piece", Kind = UploadComicKind.Volume, Number = "3", Edition = "Color" });
        UploadAddResult batman = _service.Add(_ada, Upload(_comics, "Batman #005.cbz", Cbz(null)), null, null);
        UploadAddResult special = _service.Add(_ada, Upload(_comics, "whatever.cbz", Cbz(null)), null,
            new UploadFields { ComicSeries = "Batman", Kind = UploadComicKind.None });

        Assert.All(new[] { three, pdf, color, batman, special }, result => Assert.Equal(UploadAddStatus.Added, result.Status));
        Assert.Equal("One Piece/One Piece v03.cbz", three.RelativePath);
        // A comic's book is named by its file, as in a scan.
        Assert.Equal("Romance Dawn", three.Title);
        Assert.Equal((three.BookId, "Romance Dawn"), (pdf.BookId, pdf.Title));
        Assert.Equal(three.BookId, color.BookId);
        Assert.Equal("Batman #005", batman.Title);
        Assert.Equal("Batman/Batman.cbz", special.RelativePath);
        Assert.Equal(volume, _files.Files[ComicsRoot + "/One Piece/One Piece v03.cbz"]);
        string[] layout =
        {
            "Batman/Standard #5 issue: Standard [cbz]",
            "Batman/Standard Special: Standard [cbz]",
            "One Piece/Standard v1 volume: Standard [cbz]",
            "One Piece/Standard v3 volume: Color [cbz]",
            "One Piece/Standard v3 volume: Standard [cbz, pdf]",
        };
        Assert.Equal(layout, ComicLayout());
        Assert.Equal(5, Number("SELECT COUNT(*) FROM stored_file WHERE uploaded_by_user_id = 1"));
        Assert.Equal(new[] { three.BookId, batman.BookId, special.BookId }.ToHashSet(), _hints.Added);
        Assert.Equal(new[] { three.BookId }, _hints.Updated);

        AssertAScanChangesNothing(_comics);
        Assert.Equal(layout, ComicLayout());
    }

    [Fact]
    public void Add_WhenTheresNothingToAddYet_ChangesNothing()
    {
        byte[] dune = Epub("Dune", null);
        AddFile(_books, "Dune/Dune.epub", dune);
        Scan(_books);

        string asked = Upload(_books, "dune.epub", Epub("Dune", null));
        UploadAddResult edition = _service.Add(_ada, asked, null, null);
        Assert.Equal(UploadAddStatus.NotAddable, edition.Status);
        Assert.Equal("needs-edition", edition.Preview.Plan.Code);
        Assert.NotNull(_uploads.Get(_ada, asked));
        Assert.Equal(UploadAddStatus.NotAddable, _service.Add(_ada, asked, null, Fields(" ")).Status);

        UploadAddResult same = _service.Add(_ada, Upload(_books, "copy.epub", dune), null, null);
        Assert.Equal(UploadAddStatus.NotAddable, same.Status);
        Assert.Equal("duplicate", same.Preview.Plan.Code);

        Assert.Equal(new[] { BooksRoot + "/Dune/Dune.epub" }, _files.Files.Keys.Where(path => !path.Contains("/.armaria-uploads/")));
        Assert.Equal(1, Number("SELECT COUNT(*) FROM stored_file"));
        Assert.Empty(_hints.Added);
        Assert.Equal(0, _lookups.Wakes);
    }

    [Fact]
    public void Add_AnUploadThatIsntThere_OrIsntReady()
    {
        string id = Upload(_books, "dune.epub", Epub("Dune", null));

        UploadAddResult other = _service.Add(_bea, id, null, null);
        Assert.Equal(UploadAddStatus.NotReady, other.Status);
        Assert.Equal(UploadPreviewStatus.NotFound, other.Preview.Status);

        UploadAddResult invalid = _service.Add(_ada, id, null, Fields(new string('a', 501)));
        Assert.Equal((UploadAddStatus.NotReady, UploadPreviewStatus.InvalidFields), (invalid.Status, invalid.Preview.Status));
        UploadAddResult noBook = _service.Add(_ada, id, 999, null);
        Assert.Equal((UploadAddStatus.NotReady, UploadPreviewStatus.BookNotFound), (noBook.Status, noBook.Preview.Status));

        Assert.Equal(UploadAddStatus.Added, _service.Add(_ada, id, null, null).Status);
        // Add pressed twice: the upload is over.
        UploadAddResult again = _service.Add(_ada, id, null, null);
        Assert.Equal((UploadAddStatus.NotReady, UploadPreviewStatus.NotFound), (again.Status, again.Preview.Status));
        Assert.Equal(1, Number("SELECT COUNT(*) FROM stored_file"));
    }

    [Fact]
    public void Add_NeverReplacesAFile_ThatAppearedSinceThePreview()
    {
        string id = Upload(_books, "dune.epub", Epub("Dune", null));
        string staged = Preview(id).Upload.Path;
        // There, but the folder can't be listed just now, so the plan can't know.
        byte[] other = { 9, 9, 9 };
        AddFile(_books, "Dune/Dune.epub", other);
        _files.FailList = true;
        _files.FailListFolder = BooksRoot + "/Dune";

        UploadAddResult added = _service.Add(_ada, id, null, null);

        Assert.Equal(UploadAddStatus.NameTaken, added.Status);
        Assert.Equal(other, _files.Files[BooksRoot + "/Dune/Dune.epub"]);
        Assert.True(_files.Files.ContainsKey(staged));
        Assert.NotNull(_uploads.Get(_ada, id));
        Assert.Equal(0, Number("SELECT COUNT(*) FROM stored_file"));
    }

    [Fact]
    public void Add_WhenTheFileCantBeMoved_SaysWhy_AndCanBeTriedAgain()
    {
        string id = Upload(_books, "dune.epub", Epub("Dune", null));
        string staged = Preview(id).Upload.Path;
        _files.MoveFailure = new IOException("No space left on device : '/library/Books/Dune'", 28);

        UploadAddResult failed = _service.Add(_ada, id, null, null);

        Assert.Equal(UploadAddStatus.NotWritable, failed.Status);
        Assert.Equal(Armaria.Server.Storage.WriteProblem.Full, failed.Problem);
        Assert.True(_files.Files.ContainsKey(staged));
        Assert.Equal(0, Number("SELECT COUNT(*) FROM stored_file"));
        Assert.Contains(_log.Entries, e => e.Message.StartsWith("Library \"Books\": ada's upload of \"dune.epub\" couldn't be saved as /library/Books/Dune/Dune.epub (No space left", StringComparison.Ordinal));
        Assert.Empty(_hints.Added);

        _files.MoveFailure = null;
        Assert.Equal(UploadAddStatus.Added, _service.Add(_ada, id, null, null).Status);
        Assert.Equal(new[] { "Dune: Standard [epub]" }, BookLayout());
    }

    // The library's share went away after the upload: its mount point is there and empty,
    // and nothing may be made on it.
    [Fact]
    public void Add_WhenTheLibrarysFolderHasGoneEmpty_WritesNothing()
    {
        AddFile(_books, "Emma/Emma.epub", Epub("Emma", null));
        Scan(_books);
        string id = Upload(_books, "dune.epub", Epub("Dune", null));
        Preview(id);
        _files.Files.Clear();

        UploadAddResult failed = _service.Add(_ada, id, null, null);

        Assert.Equal(UploadAddStatus.NotWritable, failed.Status);
        Assert.Equal(Armaria.Server.Storage.WriteProblem.Empty, failed.Problem);
        Assert.Empty(_files.Files);
        Assert.Equal(1, Number("SELECT COUNT(*) FROM stored_file"));
    }

    [Fact]
    public void Add_WhenTheLibrarysFolderOrTheUploadIsGone_SaysItCantBeReached()
    {
        string id = Upload(_books, "dune.epub", Epub("Dune", null));
        string staged = Preview(id).Upload.Path;
        byte[] bytes = _files.Files[staged];

        // The staged file is gone though the folder is there (a new library's share came
        // back without it).
        _files.Files.Clear();
        UploadAddResult noFile = _service.Add(_ada, id, null, null);
        Assert.Equal(UploadAddStatus.NotWritable, noFile.Status);
        Assert.Equal(Armaria.Server.Storage.WriteProblem.Missing, noFile.Problem);

        // The whole folder is gone.
        _files.Directories.Remove(BooksRoot);
        UploadAddResult noFolder = _service.Add(_ada, id, null, null);
        Assert.Equal(Armaria.Server.Storage.WriteProblem.Missing, noFolder.Problem);
        Assert.Empty(_files.Files);

        _files.Directories.Add(BooksRoot);
        _files.Files[staged] = bytes;
        Assert.Equal(UploadAddStatus.Added, _service.Add(_ada, id, null, null).Status);
    }

    [Fact]
    public void Add_WhenItCantBeRecorded_TheFileGoesBackToStaging()
    {
        string id = Upload(_books, "dune.epub", Epub("Dune", null));
        string staged = Preview(id).Upload.Path;
        _imports.Fail = true;

        UploadAddResult failed = _service.Add(_ada, id, null, null);

        Assert.Equal(UploadAddStatus.Failed, failed.Status);
        Assert.True(_files.Files.ContainsKey(staged));
        Assert.False(_files.Files.ContainsKey(BooksRoot + "/Dune/Dune.epub"));
        Assert.Equal(0, Number("SELECT COUNT(*) FROM stored_file"));
        Assert.Contains(_log.Entries, e => e.Message == "Library \"Books\": ada's upload was saved as /library/Books/Dune/Dune.epub but couldn't be recorded.");

        _imports.Fail = false;
        Assert.Equal(UploadAddStatus.Added, _service.Add(_ada, id, null, null).Status);
    }

    [Fact]
    public void Add_WhenAScanRecordedTheFileFirst_ItsThatBook()
    {
        string id = Upload(_books, "dune.epub", Epub("Dune", null));
        // A scan already walking the library sees the file the moment it's moved.
        _imports.BeforeImport = () => Scan(_books);

        UploadAddResult added = _service.Add(_ada, id, null, null);

        Assert.Equal(UploadAddStatus.Added, added.Status);
        Assert.Equal(Number("SELECT id FROM book"), added.BookId);
        Assert.Equal(new[] { "Dune: Standard [epub]" }, BookLayout());
        Assert.Null(_uploads.Get(_ada, id));
        Assert.Equal(new[] { added.BookId }, _hints.Updated);
    }

    // ---- Helpers ----

    private void AssertAScanChangesNothing(LibraryData library)
    {
        Armaria.Server.Scanning.Models.ScanSummary summary = _scanner.Scan(library, CancellationToken.None);
        Assert.Equal(Armaria.Server.Scanning.Models.WalkStatus.Complete, summary.Status);
        Assert.Equal((0, 0, 0, 0, 0, 0, 0, 0),
            (summary.Added, summary.Changed, summary.Moved, summary.Regrouped, summary.NowMissing, summary.Returned, summary.RemovedBooks, summary.Problems));
    }

    // The real import service, made to fail (or to be beaten to it) on demand.
    private sealed class FlakyImports : Armaria.Server.Services.Abstractions.IImportService
    {
        private readonly ImportService _inner;

        public FlakyImports(ImportService inner)
        {
            _inner = inner;
        }

        public bool Fail { get; set; }
        public Action BeforeImport { get; set; }

        public ImportResult ImportFile(ImportRequest request)
        {
            return _inner.ImportFile(request);
        }

        public FileRead ReadFile(LibraryData library, string relativePath)
        {
            return _inner.ReadFile(library, relativePath);
        }

        public Armaria.Server.Formats.Models.ComicInfoNames ReadComicInfo(LibraryData library, string relativePath)
        {
            return _inner.ReadComicInfo(library, relativePath);
        }

        public ImportResult Import(ImportRequest request, FileRead read)
        {
            BeforeImport?.Invoke();
            if (Fail)
            {
                throw new InvalidOperationException("the database is locked");
            }
            return _inner.Import(request, read);
        }

        public void StoreCover(FileRead read)
        {
            _inner.StoreCover(read);
        }
    }

    private string Upload(LibraryData library, string fileName, byte[] bytes)
    {
        UploadResult started = _uploads.Start(_ada, 1, library.Id, fileName, bytes.Length);
        Assert.Equal(UploadStatus.Success, started.Status);
        UploadResult sent = _uploads.Append(_ada, started.Upload.Id, 0, new MemoryStream(bytes), Cancel).GetAwaiter().GetResult();
        Assert.Equal(UploadStatus.Success, sent.Status);
        Assert.True(sent.Upload.Complete);
        return started.Upload.Id;
    }

    private UploadPreview Preview(string id, UploadFields fields = null, long? bookId = null)
    {
        return _service.Preview(_ada, id, bookId, fields);
    }

    private static UploadFields Fields(string title, params string[] authors)
    {
        return new UploadFields { Title = title, Authors = authors.ToList() };
    }

    // What Add will do with the file: it leaves staging for the planned path. Then a scan.
    private void PlaceAndScan(LibraryData library, UploadPreview preview)
    {
        Assert.Equal(UploadOutcome.Add, preview.Plan.Outcome);
        string staged = preview.Upload.Path;
        _files.Files[library.RootPath + "/" + preview.Plan.RelativePath] = _files.Files[staged];
        _files.Files.Remove(staged);
        Scan(library);
    }

    private void Scan(LibraryData library)
    {
        _scanner.Scan(library, CancellationToken.None);
    }

    private void AddFile(LibraryData library, string relativePath, byte[] bytes)
    {
        _files.Files[library.RootPath + "/" + relativePath] = bytes;
    }

    // Every file differs from the last, so none is a copy of another.
    private byte[] Epub(string title, params string[] authors)
    {
        string creators = string.Concat((authors ?? Array.Empty<string>()).Select(author => $"<dc:creator>{author}</dc:creator>"));
        string opf = TestBooks.MinimalOpf.Replace("<dc:title>Test Book</dc:title>",
            $"<dc:title>{title}</dc:title>{creators}<dc:description>{++_salt}</dc:description>");
        return TestBooks.Epub(opf: opf).ToArray();
    }

    private byte[] Mobi(string title, string author)
    {
        Dictionary<int, byte[]> exth = new Dictionary<int, byte[]>
        {
            [100] = TestBooks.Utf8(author),
            [103] = TestBooks.Utf8($"{++_salt}"),
        };
        return TestBooks.Mobi(0, 6, title, exth).ToArray();
    }

    private byte[] Cbz(string comicInfo, int width = 100, int height = 150)
    {
        List<(string, byte[])> entries = new List<(string, byte[])>
        {
            ("p1.jpg", TestImages.Encode(width, height, SkiaSharp.SKColors.Teal, SkiaSharp.SKEncodedImageFormat.Jpeg)),
            TestComics.Text("salt.txt", $"{++_salt}"),
        };
        if (comicInfo != null)
        {
            entries.Add(TestComics.Text("ComicInfo.xml", TestComics.ComicInfo(comicInfo)));
        }
        return TestComics.Cbz(entries.ToArray()).ToArray();
    }

    // "Book title: Edition [formats]" for every edition of the Books library.
    private List<string> BookLayout()
    {
        return Strings($@"
            SELECT b.title || ': ' || e.name || ' [' || (SELECT group_concat(format, ', ') FROM (SELECT f.format FROM file f WHERE f.edition_id = e.id ORDER BY f.format)) || ']'
            FROM edition e JOIN book b ON b.id = e.book_id WHERE b.library_id = {_books.Id} ORDER BY 1");
    }

    // "Series/Series edition v1 volume ch2: Edition [formats]" for every comic edition;
    // "Special" when there's no number.
    private List<string> ComicLayout()
    {
        return Strings(@"
            SELECT s.name || '/' || se.name || ' ' ||
                CASE WHEN b.volume_number IS NULL AND b.chapter_number IS NULL THEN 'Special'
                ELSE trim(
                    CASE WHEN b.volume_kind = 'issue' THEN '#' || printf('%g', b.volume_number) || ' issue'
                         WHEN b.volume_number IS NOT NULL THEN 'v' || printf('%g', b.volume_number) || ' volume' ELSE '' END ||
                    CASE WHEN b.chapter_number IS NOT NULL THEN ' ch' || printf('%g', b.chapter_number) ELSE '' END) END ||
                ': ' || e.name || ' [' || (SELECT group_concat(format, ', ') FROM (SELECT f.format FROM file f WHERE f.edition_id = e.id ORDER BY f.format)) || ']'
            FROM edition e
            JOIN book b ON b.id = e.book_id
            JOIN series_edition se ON se.id = b.series_edition_id
            JOIN series s ON s.id = se.series_id
            ORDER BY 1");
    }

    private long Number(string sql)
    {
        return long.Parse(Strings(sql).Single(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private List<string> Strings(string sql)
    {
        List<string> values = new List<string>();
        using SqliteConnection connection = _db.ConnectionManager.CreateConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            values.Add(Convert.ToString(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture));
        }
        return values;
    }

    private void Sql(string sql)
    {
        using SqliteConnection connection = _db.ConnectionManager.CreateConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Scanning;
using Armaria.Server.Scanning.Models;
using Armaria.Server.Services;
using Armaria.UnitTests.DataAccess;
using Armaria.UnitTests.Fakes;
using Armaria.UnitTests.Formats;
using Xunit;

namespace Armaria.UnitTests.Scanning;

// The scanner on a Comics library, against a real (in-memory) database and the real import
// service, with comics built in memory on the fake file system.
public sealed class ComicScannerTests : IDisposable
{
    private const string Root = "/library/Comics";

    private readonly FakeLiveHints _hints = new FakeLiveHints();
    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly FakeFileSystem _files = new FakeFileSystem();
    private readonly FakeLogService _log = new FakeLogService();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly LibraryData _library;
    private readonly LibraryScanner _scanner;

    public ComicScannerTests()
    {
        _library = new LibraryData { Name = "Comics", RootPath = Root, Type = LibraryType.Comics };
        new LibraryRepository(_db.ConnectionManager).Add(_library);
        ImportService imports = new ImportService(new ImportRepository(_db.ConnectionManager), _files, new FakeCoverService { NextCover = null }, new FakeCoverQueue());
        _scanner = new LibraryScanner(_files, new ScanRepository(_db.ConnectionManager), imports, new ScanProblemLog(_log), _log, _time, _hints);
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    [Fact]
    public void FirstScan_PlacesEveryLayout()
    {
        AddCbz("Berserk/Berserk v01.cbz");
        AddCbz("Berserk/Berserk v01 - Color.cbz");
        AddFile("Berserk/Berserk v01.pdf", TestPdfs.Pdf(3));
        AddCbz("Berserk/Berserk v02.cbz");
        AddCbz("Berserk/Berserk - Prototype.cbz");
        AddCbz("Berserk/Deluxe/Berserk Deluxe v01.cbz");
        AddCbz("One Piece/Vol 01/One Piece ch001.cbz");
        AddCbz("One Piece/One Piece ch010.5.cbz");
        AddCbz("Batman/Batman #001.cbz");

        ScanSummary summary = Scan();

        Assert.Equal(WalkStatus.Complete, summary.Status);
        Assert.Equal(9, summary.Added);
        Assert.Equal(0, summary.Problems);
        Assert.Equal(new[]
        {
            "Batman/Standard #1 issue: Standard [cbz]",
            "Berserk/Deluxe v1 volume: Standard [cbz]",
            "Berserk/Standard Special: Standard [cbz]",
            "Berserk/Standard v1 volume: Color [cbz]",
            "Berserk/Standard v1 volume: Standard [cbz, pdf]",
            "Berserk/Standard v2 volume: Standard [cbz]",
            "One Piece/Standard ch10.5: Standard [cbz]",
            "One Piece/Standard v1 volume ch1: Standard [cbz]",
        }, Layout());
        Assert.Equal("Berserk - Prototype", Scalar("SELECT title FROM book WHERE volume_number IS NULL AND chapter_number IS NULL"));
    }

    [Fact]
    public void LooseFiles_ShareASeriesByName_WithEachOtherAndAFolder()
    {
        AddCbz("Akira v01.cbz");
        AddCbz("Akira v02.cbz");
        AddCbz("Akira/Akira v03.cbz");
        AddCbz("Odd Scan v01.cbz", "<Series>Real Name</Series>");
        AddCbz("Watchmen.cbz");

        Scan();

        Assert.Equal(new[]
        {
            "Akira/Standard v1 volume: Standard [cbz]",
            "Akira/Standard v2 volume: Standard [cbz]",
            "Akira/Standard v3 volume: Standard [cbz]",
            "Real Name/Standard v1 volume: Standard [cbz]",
            "Watchmen/Standard Special: Standard [cbz]",
        }, Layout());
        Assert.Equal("3", Scalar("SELECT COUNT(*) FROM series"));
    }

    [Fact]
    public void UnmarkedFile_TakesComicInfoNumbers_AndStaysPutOnRescan()
    {
        AddCbz("Berserk/Berserk Extra.cbz", "<Series>Berserk</Series><Volume>4</Volume><Number>30</Number>");
        Scan();
        long bookId = BookIds().Single();

        ScanSummary rescan = Scan();

        Assert.Equal("Berserk/Standard v4 volume ch30: Standard [cbz]", Layout().Single());
        Assert.Equal(0, rescan.Added + rescan.Regrouped + rescan.Moved + rescan.Changed);
        Assert.Equal(bookId, BookIds().Single());
    }

    [Fact]
    public void LooseTaggedFile_KeepsItsSeriesOnRescan()
    {
        AddCbz("Odd Scan v01.cbz", "<Series>Real Name</Series>");
        Scan();

        ScanSummary rescan = Scan();

        Assert.Equal(0, rescan.Added + rescan.Regrouped);
        Assert.Equal("Real Name/Standard v1 volume: Standard [cbz]", Layout().Single());
    }

    [Fact]
    public void Rescan_WithNothingChanged_DoesNothing()
    {
        AddCbz("Berserk/Berserk v01.cbz");
        AddCbz("Berserk/Berserk - Prototype.cbz");
        Scan();
        _hints.Updated.Clear();

        ScanSummary summary = Scan();

        Assert.Equal(0, summary.Added + summary.Changed + summary.Moved + summary.Regrouped + summary.NowMissing + summary.RemovedBooks);
        Assert.Empty(_hints.Updated);
    }

    [Fact]
    public void FileMovedToAnotherSeries_KeepsItsBook_InTheNewSeries()
    {
        AddCbz("Berserk/Berserk v01.cbz");
        Scan();
        long bookId = BookIds().Single();
        long fileId = FileIds().Single();
        _hints.Updated.Clear();

        Move("Berserk/Berserk v01.cbz", "Berserk/Deluxe/Berserk Deluxe v03.cbz");
        ScanSummary summary = Scan();

        Assert.Equal(1, summary.Moved);
        Assert.Equal(bookId, BookIds().Single());
        Assert.Equal(fileId, FileIds().Single());
        Assert.Equal("Berserk/Deluxe v3 volume: Standard [cbz]", Layout().Single());
        Assert.Contains(bookId, _hints.Updated);
        // The empty Standard series edition is cleaned up.
        Assert.Equal("Deluxe", Scalar("SELECT group_concat(name) FROM series_edition"));
    }

    [Fact]
    public void RenamedSeriesFolder_MovesEveryBookToTheNewSeries()
    {
        AddCbz("Beserk/Beserk v01.cbz");
        AddCbz("Beserk/Beserk v02.cbz");
        Scan();
        List<long> books = BookIds();

        Move("Beserk/Beserk v01.cbz", "Berserk/Berserk v01.cbz");
        Move("Beserk/Beserk v02.cbz", "Berserk/Berserk v02.cbz");
        Scan();

        Assert.Equal(books, BookIds());
        Assert.Equal(new[] { "Berserk/Standard v1 volume: Standard [cbz]", "Berserk/Standard v2 volume: Standard [cbz]" }, Layout());
        Assert.Equal("Berserk", Scalar("SELECT group_concat(name) FROM series"));
    }

    [Fact]
    public void SpecialWithANumberSetByHand_KeepsItWhenMoved()
    {
        AddCbz("Berserk/Berserk - Prototype.cbz");
        Scan();
        Execute("UPDATE book SET volume_number = 0, volume_kind = 'volume'");

        Move("Berserk/Berserk - Prototype.cbz", "Berserk/Extras/Berserk - Prototype.cbz");
        Scan();

        Assert.Equal("Berserk/Extras v0 volume: Standard [cbz]", Layout().Single());
    }

    [Fact]
    public void FoldersTheConventionDoesntAllow_AreLoggedAndSkipped()
    {
        AddCbz("One Piece/Vol 01/Extras/One Piece ch001.cbz");
        AddCbz("Manga/One Piece/Color/Vol 01/One Piece ch001.cbz");

        ScanSummary summary = Scan();

        Assert.Equal(0, summary.Added);
        Assert.Equal(2, summary.Problems);
        Assert.Empty(BookIds());
        Assert.Contains(_log.Entries, e => e.Message.Contains("Only a volume folder"));
        Assert.Contains(_log.Entries, e => e.Message.Contains("Too many folders"));
    }

    [Fact]
    public void KnownFileMovedIntoADisallowedFolder_IsMissing_AndComesBackWithItsBook()
    {
        AddCbz("Berserk/Berserk v01.cbz");
        Scan();
        long bookId = BookIds().Single();
        long fileId = FileIds().Single();

        Move("Berserk/Berserk v01.cbz", "Berserk/Vol 01/Extras/Berserk v01.cbz");
        ScanSummary away = Scan();

        Assert.Equal(1, away.NowMissing);
        Assert.Equal(1, away.Problems);
        Assert.NotNull(Scalar("SELECT missing_since FROM stored_file"));

        Move("Berserk/Vol 01/Extras/Berserk v01.cbz", "Berserk/Berserk Vol 1.cbz");
        ScanSummary back = Scan();

        Assert.Equal(1, back.Moved);
        Assert.Null(Scalar("SELECT missing_since FROM stored_file"));
        Assert.Equal(bookId, BookIds().Single());
        Assert.Equal(fileId, FileIds().Single());
    }

    [Fact]
    public void ComicEpubs_AreVolumes_WithTheirPagesAndDirection()
    {
        AddFile("Harbor Lights/Harbor Lights v01.epub", ComicEpub(985));
        AddCbz("Harbor Lights/Harbor Lights v02.cbz");
        AddFile("Harbor Lights/Harbor Lights v02.epub", ComicEpub(1801));
        AddFile("Harbor Lights/Harbor Lights v02.pdf", TestPdfs.Pdf(3));
        // A comic EPUB named .cbz: the content decides.
        AddFile("Harbor Lights/Harbor Lights v03.cbz", ComicEpub(2701));

        ScanSummary summary = Scan();

        Assert.Equal(0, summary.Problems);
        Assert.Equal(new[]
        {
            "Harbor Lights/Standard v1 volume: Standard [epub]",
            "Harbor Lights/Standard v2 volume: Standard [cbz, epub, pdf]",
            "Harbor Lights/Standard v3 volume: Standard [epub]",
        }, Layout());
        Assert.Equal("Harbor Lights (Manga) Volume 1", Scalar("SELECT title FROM book WHERE volume_number = 1"));
        Assert.Equal("rtl", Scalar("SELECT reading_direction FROM book WHERE volume_number = 1"));
        Assert.Equal("2", Scalar("SELECT page_count FROM edition e JOIN book b ON b.id = e.book_id WHERE b.volume_number = 1"));
        Assert.Equal(new[] { "OEBPS/image/cover.jpg|985|1400|1", "OEBPS/image/i-000.jpg|985|1400|1" }, Strings(@"
            SELECT r.entry_name || '|' || r.width || '|' || r.height || '|' || r.size_bytes
            FROM stored_file_resource r JOIN stored_file s ON s.id = r.stored_file_id
            WHERE s.relative_path = 'Harbor Lights/Harbor Lights v01.epub' ORDER BY r.resource_index"));
        // The EPUB's own series isn't a second series beside the folder's.
        Assert.Equal("Harbor Lights", Assert.Single(Strings("SELECT name FROM series")));
    }

    [Fact]
    public void EpubsThatArentComics_BelongInABooksLibrary()
    {
        AddFile("Dune/Dune.epub", TestBooks.Epub().ToArray());
        // An EPUB renamed .cbz: the content decides.
        AddFile("Dune/Dune v01.cbz", TestBooks.Epub(new Dictionary<string, string> { ["x.txt"] = "unique" }).ToArray());

        ScanSummary summary = Scan();

        Assert.Equal(0, summary.Added);
        Assert.Equal(2, summary.Problems);
        Assert.Equal(2, _log.Entries.Count(e => e.Message.Contains("EPUB books belong in a Books library.")));
    }

    [Fact]
    public void ComicRenamedEpub_InABooksLibrary_IsUnsupported()
    {
        LibraryData books = new LibraryData { Name = "Books", RootPath = "/library/Books", Type = LibraryType.Books };
        new LibraryRepository(_db.ConnectionManager).Add(books);
        _files.Files["/library/Books/Dune/Dune.epub"] = Cbz("Dune/Dune.epub", null);

        ScanSummary summary = _scanner.Scan(books, CancellationToken.None);

        Assert.Equal(0, summary.Added);
        Assert.Contains(_log.Entries, e => e.Message.Contains("Comic archives belong in a Comics library."));
    }

    [Fact]
    public void ChangedInPlace_KeepsPageSizesAndSpreads()
    {
        AddCbz("Berserk/Berserk v01.cbz");
        Scan();

        AddFile("Berserk/Berserk v01.cbz", TestComics.Cbz(
            TestComics.Text("ComicInfo.xml", TestComics.ComicInfo("", @"<Page Image=""1"" DoublePage=""True"" />")),
            ("p1.jpg", TestComics.Jpeg(100, 150)),
            ("p2.jpg", TestComics.Jpeg(200, 150))).ToArray());
        _files.ModifiedTimes[Root + "/Berserk/Berserk v01.cbz"] = 5000;
        ScanSummary summary = Scan();

        Assert.Equal(1, summary.Changed);
        Assert.Equal("p1.jpg|100|150|0,p2.jpg|200|150|1", Scalar(@"
            SELECT group_concat(entry_name || '|' || width || '|' || height || '|' || double_page, ',')
            FROM (SELECT * FROM stored_file_resource ORDER BY resource_index)"));
    }

    [Fact]
    public void RemovedForGood_TakesItsSeriesEditionSeriesAndPeople()
    {
        AddCbz("Berserk/Berserk v01.cbz", "<Writer>Kentaro Miura</Writer>");
        AddCbz("Akira/Akira v01.cbz", "<Writer>Katsuhiro Otomo</Writer>");
        Scan();

        _files.Files.Remove(Root + "/Berserk/Berserk v01.cbz");
        Scan();
        _time.Now = _time.Now.AddDays(8);
        ScanSummary summary = Scan();

        Assert.Equal(1, summary.RemovedBooks);
        Assert.Equal("Akira", Scalar("SELECT group_concat(name) FROM series"));
        Assert.Equal("1", Scalar("SELECT COUNT(*) FROM series_edition"));
        Assert.Equal("Katsuhiro Otomo", Scalar("SELECT group_concat(name) FROM person"));
    }

    [Fact]
    public void ReadingDirection_ComesFromComicInfo()
    {
        AddCbz("Berserk/Berserk v01.cbz", "<Manga>YesAndRightToLeft</Manga>");

        Scan();

        Assert.Equal("rtl", Scalar("SELECT reading_direction FROM book"));
    }

    private ScanSummary Scan()
    {
        return _scanner.Scan(_library, CancellationToken.None);
    }

    // Each CBZ is made unique by its path, so no two are copies of each other.
    private void AddCbz(string relativePath, string comicInfo = null)
    {
        AddFile(relativePath, Cbz(relativePath, comicInfo));
    }

    private static byte[] Cbz(string relativePath, string comicInfo)
    {
        List<(string, byte[])> entries = new List<(string, byte[])>
        {
            ("p1.jpg", TestComics.Jpeg(100, 150)),
            TestComics.Text("source.txt", relativePath),
        };
        if (comicInfo != null)
        {
            entries.Add(TestComics.Text("ComicInfo.xml", TestComics.ComicInfo(comicInfo)));
        }
        return TestComics.Cbz(entries.ToArray()).ToArray();
    }

    // Two pages of the given width (which also makes each file's bytes its own).
    private static byte[] ComicEpub(int width)
    {
        return TestComics.Epub(
            new[] { ("cover.jpg", TestComics.Jpeg(width, 1400)), ("i-000.jpg", TestComics.Jpeg(width, 1400)) },
            metadata: @"<meta property=""belongs-to-collection"">Harbor Lights (Manga)</meta>").ToArray();
    }

    private void AddFile(string relativePath, byte[] bytes)
    {
        _files.Files[Root + "/" + relativePath] = bytes;
    }

    private void Move(string from, string to)
    {
        _files.Files[Root + "/" + to] = _files.Files[Root + "/" + from];
        _files.Files.Remove(Root + "/" + from);
    }

    private List<long> BookIds()
    {
        return Strings("SELECT id FROM book ORDER BY id").Select(long.Parse).ToList();
    }

    private List<long> FileIds()
    {
        return Strings("SELECT id FROM file ORDER BY id").Select(long.Parse).ToList();
    }

    // "Series/Series edition v1 volume ch2: Edition [formats]" for every edition; "Special"
    // when there's no number.
    private List<string> Layout()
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

    private string Scalar(string sql)
    {
        return Strings(sql).FirstOrDefault();
    }

    private void Execute(string sql)
    {
        using SqliteConnection connection = _db.ConnectionManager.CreateConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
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
            values.Add(reader.IsDBNull(0) ? null : Convert.ToString(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture));
        }
        return values;
    }
}

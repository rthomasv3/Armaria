using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Logging;
using Armaria.Server.Scanning;
using Armaria.Server.Scanning.Models;
using Armaria.Server.Services;
using Armaria.UnitTests.DataAccess;
using Armaria.UnitTests.Fakes;
using Armaria.UnitTests.Formats;
using Xunit;

namespace Armaria.UnitTests.Scanning;

// The scanner against a real (in-memory) database and the real import service, with
// books built in memory on the fake file system.
public sealed class LibraryScannerTests : IDisposable
{
    private readonly FakeLiveHints _hints = new FakeLiveHints();
    private const string Root = "/library/Books";

    private readonly InMemoryDatabase _db = new InMemoryDatabase();
    private readonly FakeFileSystem _files = new FakeFileSystem();
    private readonly FakeLogService _log = new FakeLogService();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly LibraryData _library;
    private readonly LibraryScanner _scanner;

    public LibraryScannerTests()
    {
        _library = new LibraryData { Name = "Books", RootPath = Root, Type = LibraryType.Books };
        new LibraryRepository(_db.ConnectionManager).Add(_library);
        ImportService imports = new ImportService(new ImportRepository(_db.ConnectionManager), _files, new FakeCoverService { NextCover = null }, new FakeCoverQueue());
        _scanner = new LibraryScanner(_files, new ScanRepository(_db.ConnectionManager), imports, new ScanProblemLog(_log), _log, _time, _hints);
    }

    public void Dispose()
    {
        _db.Dispose();
    }

    [Fact]
    public void FirstScan_ImportsBooksEditionsAndFormats()
    {
        AddEpub("Frank Herbert/Dune/Dune.epub", "Dune");
        AddMobi("Frank Herbert/Dune/Dune.mobi", "Dune");
        AddEpub("Frank Herbert/Dune/Dune - Illustrated.epub", "Dune (Illustrated)");
        AddEpub("Misc/Neuromancer.epub", "Neuromancer");
        AddFile("Frank Herbert/Dune/cover.jpg", new byte[] { 1 });

        ScanSummary summary = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(WalkStatus.Complete, summary.Status);
        Assert.Equal(4, summary.Added);
        Assert.Equal(new[] { "Dune", "Neuromancer" }, Titles());
        // Two new books hinted as added; more files into Dune also hint it as updated,
        // which the hub's batch folds into added.
        Assert.Equal(BookIds().ToHashSet(), _hints.Added);
        Assert.Subset(_hints.Added, _hints.Updated);
        Assert.Equal(new[] { "Dune: Illustrated [epub]", "Dune: Standard [epub, mobi]", "Neuromancer: Standard [epub]" }, Layout());
        Assert.Contains(_log.Entries, e => e.Message.StartsWith("Scanned \"Books\"") && e.Message.Contains("4 added"));
    }

    [Fact]
    public void Rescan_WithNothingChanged_DoesNothing()
    {
        AddEpub("Dune/Dune.epub", "Dune");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);
        long fileId = FileIds().Single();

        ScanSummary summary = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(0, summary.Added + summary.Changed + summary.Moved + summary.Regrouped + summary.NowMissing + summary.RemovedBooks);
        Assert.Equal(fileId, FileIds().Single());
    }

    [Fact]
    public void MovedFile_KeepsItsBookAndFileRows()
    {
        AddEpub("Dune/Dune.epub", "Dune");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);
        long bookId = BookIds().Single();
        long fileId = FileIds().Single();

        Move("Dune/Dune.epub", "Frank Herbert/Dune/Dune.epub");
        ScanSummary summary = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(1, summary.Moved);
        Assert.Equal(0, summary.Added + summary.Regrouped + summary.NowMissing);
        Assert.Equal(bookId, BookIds().Single());
        Assert.Equal(fileId, FileIds().Single());
        Assert.Equal("Frank Herbert/Dune/Dune.epub", Paths().Single());
    }

    [Fact]
    public void RenamedBookFolder_KeepsTheBook()
    {
        AddEpub("Dune/Dune.epub", "Dune");
        AddMobi("Dune/Dune.mobi", "Dune");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);
        long bookId = BookIds().Single();

        Move("Dune/Dune.epub", "Dune Saga/Dune Saga.epub");
        Move("Dune/Dune.mobi", "Dune Saga/Dune Saga.mobi");
        ScanSummary summary = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(2, summary.Moved);
        Assert.Equal(0, summary.Regrouped);
        Assert.Equal(bookId, BookIds().Single());
    }

    [Fact]
    public void MissingFile_IsMarked_AndComesBack()
    {
        AddEpub("Dune/Dune.epub", "Dune");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);
        byte[] bytes = _files.Files[Root + "/Dune/Dune.epub"];
        _files.Files.Remove(Root + "/Dune/Dune.epub");
        AddEpub("Other/Other.epub", "Other");

        long duneId = BookIds().Single();
        _hints.Added.Clear();
        ScanSummary gone = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(1, gone.NowMissing);
        Assert.Equal(new HashSet<long> { duneId }, _hints.Updated);
        Assert.Single(_hints.Added);
        Assert.Equal(_time.NowMs, MissingSince("Dune/Dune.epub"));
        Assert.Equal(new[] { "Dune", "Other" }, Titles());

        _files.Files[Root + "/Dune/Dune.epub"] = bytes;
        ScanSummary back = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(1, back.Returned);
        Assert.Null(MissingSince("Dune/Dune.epub"));
        Assert.Contains(duneId, _hints.Updated);
    }

    [Fact]
    public void MissingForOverSevenDays_IsRemovedWithItsBook()
    {
        AddEpub("Dune/Dune.epub", "Dune");
        AddEpub("Other/Other.epub", "Other");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);
        _files.Files.Remove(Root + "/Dune/Dune.epub");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);

        _time.Advance(TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1));
        ScanSummary sixDays = _scanner.Scan(_library, System.Threading.CancellationToken.None);
        Assert.Equal(0, sixDays.RemovedMissing);
        Assert.Equal(new[] { "Dune", "Other" }, Titles());

        _time.Advance(TimeSpan.FromMinutes(1));
        long duneId = BookIds().First();
        ScanSummary sevenDays = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(1, sevenDays.RemovedMissing);
        Assert.Equal(new HashSet<long> { duneId }, _hints.Removed);
        Assert.Equal(1, sevenDays.RemovedBooks);
        Assert.Equal(new[] { "Other" }, Titles());
        Assert.Equal(new[] { "Other/Other.epub" }, Paths());
    }

    [Fact]
    public void MissingFormat_IsRemovedAlone_TheBookStays()
    {
        AddEpub("Dune/Dune.epub", "Dune");
        AddMobi("Dune/Dune.mobi", "Dune");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);
        _files.Files.Remove(Root + "/Dune/Dune.mobi");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);

        _time.Advance(TimeSpan.FromDays(8));
        ScanSummary summary = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(1, summary.RemovedMissing);
        Assert.Equal(0, summary.RemovedBooks);
        Assert.Equal(new[] { "Dune: Standard [epub]" }, Layout());
    }

    [Fact]
    public void OfflineShare_NeverRemovesAnything()
    {
        AddEpub("Dune/Dune.epub", "Dune");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);
        _files.Files.Clear();

        _time.Advance(TimeSpan.FromDays(30));
        _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(new[] { "Dune" }, Titles());
        Assert.Null(MissingSince("Dune/Dune.epub"));
    }

    [Fact]
    public void ChangedInPlace_KeepsTheBookAndItsMetadata()
    {
        AddEpub("Dune/Dune.epub", "Dune");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);
        long bookId = BookIds().Single();
        long fileId = FileIds().Single();
        string oldHash = Hashes().Single();

        AddEpub("Dune/Dune.epub", "Dune, revised and expanded");
        _files.ModifiedTimes[Root + "/Dune/Dune.epub"] = 2000;
        ScanSummary summary = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(1, summary.Changed);
        Assert.Equal(bookId, BookIds().Single());
        Assert.Equal(fileId, FileIds().Single());
        Assert.NotEqual(oldHash, Hashes().Single());
        Assert.Equal(new[] { "Dune" }, Titles());
    }

    [Fact]
    public void ChangedToBroken_IsMarkedMissingAndLoggedOnce()
    {
        AddEpub("Dune/Dune.epub", "Dune");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);

        AddFile("Dune/Dune.epub", new byte[] { 1, 2, 3 });
        ScanSummary first = _scanner.Scan(_library, System.Threading.CancellationToken.None);
        ScanSummary second = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(1, first.NowMissing);
        Assert.Equal(1, first.Problems);
        Assert.Equal(0, second.Problems);
        Assert.NotNull(MissingSince("Dune/Dune.epub"));
        Assert.Single(_log.Entries, e => e.Severity == LogSeverity.Warn && e.Message.StartsWith("Can't import \"Dune/Dune.epub\" in library \"Books\""));
        Assert.Equal(new[] { "Dune" }, Titles());
    }

    [Fact]
    public void CopyOfAPresentFile_IsItsOwnBook()
    {
        AddEpub("Dune/Dune.epub", "Dune");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);

        _files.Files[Root + "/Copies/Dune.epub"] = _files.Files[Root + "/Dune/Dune.epub"];
        ScanSummary summary = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(1, summary.Added);
        Assert.Equal(0, summary.Moved);
        Assert.Equal(2, BookIds().Count);
    }

    [Fact]
    public void NewSuffix_MovesTheFileToAnotherEditionOfTheSameBook()
    {
        AddEpub("Dune/Dune.epub", "Dune");
        AddMobi("Dune/Dune.mobi", "Dune");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);
        long bookId = BookIds().Single();

        Move("Dune/Dune.mobi", "Dune/Dune - Kindle.mobi");
        ScanSummary summary = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(1, summary.Moved);
        Assert.Equal(1, summary.Regrouped);
        Assert.Equal(bookId, BookIds().Single());
        Assert.Equal(new[] { "Dune: Kindle [mobi]", "Dune: Standard [epub]" }, Layout());
    }

    [Fact]
    public void SplitBook_TheOriginalStaysWithTheBiggerGroup()
    {
        AddEpub("Dune/Dune.epub", "Dune");
        AddMobi("Dune/Dune.mobi", "Dune");
        AddEpub("Dune/Dune - Illustrated.epub", "Dune");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);
        long bookId = BookIds().Single();

        // The illustrated file leaves the folder: it's a book of its own now.
        Move("Dune/Dune - Illustrated.epub", "Misc/Dune Illustrated.epub");
        ScanSummary summary = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(1, summary.Regrouped);
        Assert.Equal(0, summary.RemovedBooks);
        Assert.Equal(2, BookIds().Count);
        Assert.Contains(bookId, BookIds());
        Assert.Contains("Dune: Standard [epub, mobi]", Layout());
    }

    [Fact]
    public void BookLeftWithoutFiles_IsRemoved()
    {
        AddEpub("Dune/Dune.epub", "Dune");
        AddEpub("Dune Messiah/Dune Messiah.epub", "Dune Messiah");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);

        // Both files now belong to one book folder.
        Move("Dune Messiah/Dune Messiah.epub", "Dune/Dune - Messiah.epub");
        ScanSummary summary = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(1, summary.RemovedBooks);
        Assert.Equal(new[] { "Dune: Messiah [epub]", "Dune: Standard [epub]" }, Layout());
    }

    [Fact]
    public void UnsupportedAndBrokenFiles_AreLoggedOnceAndNotImported()
    {
        AddFile("Old/Book.lit", new byte[] { 1 });
        AddFile("Broken/Broken.epub", new byte[] { 1, 2, 3 });
        AddEpub("Dune/Dune.epub", "Dune");

        ScanSummary first = _scanner.Scan(_library, System.Threading.CancellationToken.None);
        ScanSummary second = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(2, first.Problems);
        Assert.Equal(0, second.Problems);
        Assert.Equal(new[] { "Dune" }, Titles());
        Assert.Equal(2, _log.Entries.Count(e => e.Severity == LogSeverity.Warn && e.Message.StartsWith("Can't import")));
        Assert.Contains(_log.Entries, e => e.Message.Contains("\"Old/Book.lit\"") && e.Message.Contains("(LIT) files aren't supported"));
    }

    [Fact]
    public void BrokenFileThatGetsFixed_IsImported()
    {
        AddFile("Dune/Dune.epub", new byte[] { 1, 2, 3 });
        _scanner.Scan(_library, System.Threading.CancellationToken.None);

        AddEpub("Dune/Dune.epub", "Dune");
        ScanSummary summary = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(1, summary.Added);
        Assert.Equal(new[] { "Dune" }, Titles());
    }

    [Fact]
    public void Shutdown_StopsBetweenFiles_AndMarksNothingMissing()
    {
        AddEpub("A/A.epub", "A");
        AddEpub("B/B.epub", "B");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);
        _files.Files.Remove(Root + "/A/A.epub");
        AddEpub("C/C.epub", "C");
        using System.Threading.CancellationTokenSource stopping = new System.Threading.CancellationTokenSource();
        stopping.Cancel();

        ScanSummary summary = _scanner.Scan(_library, stopping.Token);

        Assert.Equal(WalkStatus.Cancelled, summary.Status);
        Assert.Equal(0, summary.NowMissing + summary.Added);
        Assert.Null(MissingSince("A/A.epub"));
        Assert.Equal(new[] { "A", "B" }, Titles());
        Assert.Contains(_log.Entries, e => e.Message.StartsWith("Stopped scanning \"Books\" for shutdown"));
    }

    [Fact]
    public void UnreachableRoot_ChangesNothing()
    {
        AddEpub("Dune/Dune.epub", "Dune");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);
        _files.Files.Clear();

        ScanSummary summary = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(WalkStatus.RootMissing, summary.Status);
        Assert.Null(MissingSince("Dune/Dune.epub"));
        Assert.Contains(_log.Entries, e => e.Severity == LogSeverity.Warn && e.Message.StartsWith("Skipped scanning \"Books\""));
    }

    // What a share that isn't mounted leaves: the folder, empty (or with only the uploads
    // folder an upload attempt made on it).
    [Fact]
    public void EmptyRoot_ChangesNothing()
    {
        AddEpub("Dune/Dune.epub", "Dune");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);
        _files.Files.Clear();
        _files.Directories.Add(Root);
        _files.Directories.Add(Root + "/.armaria-uploads");

        ScanSummary summary = _scanner.Scan(_library, System.Threading.CancellationToken.None);

        Assert.Equal(WalkStatus.RootEmpty, summary.Status);
        Assert.Null(MissingSince("Dune/Dune.epub"));
    }

    [Fact]
    public void EmptyRoot_Forced_MarksEverythingMissing_AndTheFilesComeBack()
    {
        AddEpub("Dune/Dune.epub", "Dune");
        byte[] dune = _files.Files[Root + "/Dune/Dune.epub"];
        _scanner.Scan(_library, System.Threading.CancellationToken.None);
        _files.Files.Clear();
        _files.Directories.Add(Root);

        ScanSummary forced = _scanner.Scan(_library, System.Threading.CancellationToken.None, force: true);

        Assert.Equal(WalkStatus.Complete, forced.Status);
        Assert.Equal(1, forced.NowMissing);
        Assert.NotNull(MissingSince("Dune/Dune.epub"));
        Assert.Contains(_log.Entries, e => e.Message.StartsWith("Force scanned \"Books\""));

        // Later scans of the still-empty folder are skipped again, so nothing is removed
        // however long it stays empty; the book is back when its file is.
        _time.Advance(TimeSpan.FromDays(30));
        Assert.Equal(WalkStatus.RootEmpty, _scanner.Scan(_library, System.Threading.CancellationToken.None).Status);
        _files.Files[Root + "/Dune/Dune.epub"] = dune;
        ScanSummary back = _scanner.Scan(_library, System.Threading.CancellationToken.None);
        Assert.Equal(1, back.Returned);
        Assert.Equal(0, back.RemovedBooks);
        Assert.Null(MissingSince("Dune/Dune.epub"));
    }

    [Fact]
    public void MissingRoot_Forced_IsStillSkipped()
    {
        AddEpub("Dune/Dune.epub", "Dune");
        _scanner.Scan(_library, System.Threading.CancellationToken.None);
        _files.Files.Clear();

        ScanSummary summary = _scanner.Scan(_library, System.Threading.CancellationToken.None, force: true);

        Assert.Equal(WalkStatus.RootMissing, summary.Status);
        Assert.Null(MissingSince("Dune/Dune.epub"));
    }

    private void AddEpub(string relativePath, string title)
    {
        string opf = TestBooks.MinimalOpf.Replace("<dc:title>Test Book</dc:title>", $"<dc:title>{title}</dc:title>");
        AddFile(relativePath, TestBooks.Epub(opf: opf).ToArray());
    }

    private void AddMobi(string relativePath, string title)
    {
        AddFile(relativePath, TestBooks.Mobi(0, 6, title, new Dictionary<int, byte[]>()).ToArray());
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

    private List<string> Titles()
    {
        return Strings("SELECT title FROM book ORDER BY title");
    }

    private List<long> BookIds()
    {
        return Strings("SELECT id FROM book ORDER BY id").Select(long.Parse).ToList();
    }

    private List<long> FileIds()
    {
        return Strings("SELECT id FROM file ORDER BY id").Select(long.Parse).ToList();
    }

    private List<string> Paths()
    {
        return Strings("SELECT relative_path FROM stored_file ORDER BY relative_path");
    }

    private List<string> Hashes()
    {
        return Strings("SELECT sha256 FROM stored_file ORDER BY id");
    }

    // "Book title: Edition [formats]" for every edition.
    private List<string> Layout()
    {
        return Strings(@"
            SELECT b.title || ': ' || e.name || ' [' || (SELECT group_concat(format, ', ') FROM (SELECT f.format FROM file f WHERE f.edition_id = e.id ORDER BY f.format)) || ']'
            FROM edition e JOIN book b ON b.id = e.book_id ORDER BY 1");
    }

    private long? MissingSince(string relativePath)
    {
        return Scalar($"SELECT missing_since FROM stored_file WHERE relative_path = '{relativePath}'");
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

    private long? Scalar(string sql)
    {
        using SqliteConnection connection = _db.ConnectionManager.CreateConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        object value = command.ExecuteScalar();
        return value == null || value is DBNull ? null : (long)value;
    }

    private void Sql(string sql)
    {
        using SqliteConnection connection = _db.ConnectionManager.CreateConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}

using System.Linq;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Logging;
using Armaria.Server.Scanning;
using Armaria.Server.Scanning.Models;
using Armaria.Server.Services;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Scanning;

public sealed class ScanQueueTests
{
    private readonly FakeLibraryRepository _libraries = new FakeLibraryRepository();
    private readonly FakeLibraryScanner _scanner = new FakeLibraryScanner();
    private readonly FakeLogService _log = new FakeLogService();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly FakeCoverService _covers = new FakeCoverService();
    private readonly FakeLookupQueue _lookups = new FakeLookupQueue();
    private readonly FakeLiveHints _hints = new FakeLiveHints();
    private readonly FakeFileSystem _files = new FakeFileSystem();
    private readonly ScanQueue _queue;
    private readonly long _books;
    private readonly long _manga;

    public ScanQueueTests()
    {
        _books = _libraries.Add(new LibraryData { Name = "Books", RootPath = "/b", Type = LibraryType.Books });
        _manga = _libraries.Add(new LibraryData { Name = "Manga", RootPath = "/m", Type = LibraryType.Comics });
        _queue = new ScanQueue(_libraries, _scanner, _covers, _lookups, _log, _time, _hints,
            new UploadService(_libraries, _files, _log, _time));
    }

    [Fact]
    public void EveryStateChange_SendsAScanHint()
    {
        _queue.Request(_books, "test");
        Assert.Equal(new[] { _books }, _hints.ScanHints);

        _queue.RunQueued(System.Threading.CancellationToken.None);

        // Queued, then scanning, then idle.
        Assert.Equal(new[] { _books, _books, _books }, _hints.ScanHints);
    }

    // Each scan first clears out what's been left in the library's upload staging folder.
    [Fact]
    public void Scan_SweepsOldStagedUploads()
    {
        _files.WriteAllBytes("/b/.armaria-uploads/old.part", new byte[3]);
        _files.ModifiedTimes["/b/.armaria-uploads/old.part"] = _time.NowMs - 25L * 60 * 60 * 1000;
        _files.WriteAllBytes("/b/.armaria-uploads/new.part", new byte[3]);
        _files.ModifiedTimes["/b/.armaria-uploads/new.part"] = _time.NowMs - 60 * 1000;
        _files.WriteAllBytes("/m/.armaria-uploads/old.part", new byte[3]);
        _files.ModifiedTimes["/m/.armaria-uploads/old.part"] = _time.NowMs - 25L * 60 * 60 * 1000;

        _queue.Request(_books, "test");
        _queue.RunQueued(System.Threading.CancellationToken.None);

        Assert.False(_files.FileExists("/b/.armaria-uploads/old.part"));
        Assert.True(_files.FileExists("/b/.armaria-uploads/new.part"));
        // The other library's folder waits for its own scan.
        Assert.True(_files.FileExists("/m/.armaria-uploads/old.part"));
    }

    [Fact]
    public void ForcedRequest_ForcesThatScanOnly()
    {
        _queue.Request(_manga, "test");
        _queue.Request(_books, "test");
        // Already queued: the scan that's waiting becomes the forced one.
        _queue.Request(_books, "Force scan", force: true);
        _queue.RunQueued(System.Threading.CancellationToken.None);

        Assert.Equal(new[] { _manga, _books }, _scanner.Scanned);
        Assert.Equal(new[] { _books }, _scanner.Forced);

        _queue.Request(_books, "test");
        _queue.RunQueued(System.Threading.CancellationToken.None);
        Assert.Equal(new[] { _books }, _scanner.Forced);
    }

    [Fact]
    public void RepeatedRequests_ScanOnce_InOrder()
    {
        _queue.Request(_manga, "test");
        _queue.Request(_books, "test");
        _queue.Request(_manga, "test");

        Assert.Equal(ScanState.Queued, _queue.GetStatus(_books).State);
        _queue.RunQueued(System.Threading.CancellationToken.None);

        Assert.Equal(new[] { _manga, _books }, _scanner.Scanned);
        Assert.Equal(ScanState.Idle, _queue.GetStatus(_books).State);
    }

    [Fact]
    public void RequestsDuringAScan_CollapseIntoOneFollowUp()
    {
        int calls = 0;
        _scanner.During = library =>
        {
            Assert.Equal(ScanState.Scanning, _queue.GetStatus(library.Id).State);
            if (calls++ == 0)
            {
                _queue.Request(library.Id, "change");
                _queue.Request(library.Id, "change");
                _queue.Request(library.Id, "change");
            }
        };

        _queue.Request(_books, "button");
        _queue.RunQueued(System.Threading.CancellationToken.None);

        Assert.Equal(new[] { _books, _books }, _scanner.Scanned);
    }

    [Fact]
    public void RequestAll_QueuesEveryLibrary()
    {
        _queue.RequestAll("startup");
        _queue.RunQueued(System.Threading.CancellationToken.None);

        Assert.Equal(new[] { _books, _manga }.OrderBy(i => i), _scanner.Scanned.OrderBy(i => i));
    }

    [Fact]
    public void FinishedScan_IsKeptAsTheLastScan()
    {
        _queue.Request(_books, "button");
        _queue.RunQueued(System.Threading.CancellationToken.None);

        LastScan last = _queue.GetStatus(_books).LastScan;
        Assert.Equal(2, last.Summary.Added);
        Assert.Equal(_time.NowMs, last.StartedAt);
        Assert.Null(last.Error);
        Assert.Null(_queue.GetStatus(_manga).LastScan);
    }

    [Fact]
    public void DeletedLibrary_IsSkipped()
    {
        _queue.Request(_books, "button");
        _libraries.Delete(_books);

        _queue.RunQueued(System.Threading.CancellationToken.None);

        Assert.Empty(_scanner.Scanned);
        Assert.Null(_queue.GetStatus(_books).LastScan);
    }

    [Fact]
    public void FailingScan_IsLoggedAndTheQueueCarriesOn()
    {
        _scanner.Throw = true;
        _queue.Request(_books, "button");
        _queue.Request(_manga, "button");

        _queue.RunQueued(System.Threading.CancellationToken.None);

        Assert.Equal(2, _scanner.Scanned.Count);
        Assert.Equal("database is locked", _queue.GetStatus(_books).LastScan.Error);
        Assert.Contains(_log.Entries, e => e.Severity == LogSeverity.Error && e.Message == $"Scanning library {_books} failed.");
    }

    [Fact]
    public void UnusedCovers_AreRemoved_AndLookupsWoken_OncePerBatchOfScans()
    {
        _queue.RunQueued(System.Threading.CancellationToken.None);
        Assert.Equal(0, _covers.RemoveOrphansCalls);
        Assert.Equal(0, _lookups.Wakes);

        _queue.Request(_books, "button");
        _queue.Request(_manga, "button");
        _queue.RunQueued(System.Threading.CancellationToken.None);

        Assert.Equal(1, _covers.RemoveOrphansCalls);
        Assert.Equal(1, _lookups.Wakes);
    }

    [Fact]
    public void Shutdown_StopsTakingScans()
    {
        using System.Threading.CancellationTokenSource stopping = new System.Threading.CancellationTokenSource();
        _scanner.During = _ => stopping.Cancel();
        _queue.Request(_books, "button");
        _queue.Request(_manga, "button");

        _queue.RunQueued(stopping.Token);

        Assert.Equal(new[] { _books }, _scanner.Scanned);
        Assert.Equal(ScanState.Queued, _queue.GetStatus(_manga).State);
        Assert.Equal(0, _covers.RemoveOrphansCalls);
        Assert.Equal(0, _lookups.Wakes);
    }
}

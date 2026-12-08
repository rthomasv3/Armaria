using System;
using System.Linq;
using Armaria.Server;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Scanning;
using Armaria.Server.Scanning.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Scanning;

public sealed class ScanSchedulerTests
{
    private const string Root = "/library/Books";

    private readonly FakeLibraryRepository _libraries = new FakeLibraryRepository();
    private readonly FakeScanQueue _queue = new FakeScanQueue();
    private readonly FakeFileSystem _files = new FakeFileSystem();
    private readonly FakeLogService _log = new FakeLogService();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly long _id;

    public ScanSchedulerTests()
    {
        _id = _libraries.Add(new LibraryData { Name = "Books", RootPath = Root, Type = LibraryType.Books });
        _files.WriteAllBytes(Root + "/Dune/Dune.epub", new byte[1]);
    }

    [Theory]
    [InlineData("cifs", true)]
    [InlineData("smb3", true)]
    [InlineData("nfs4", true)]
    [InlineData("fuse.sshfs", true)]
    [InlineData("fuse.gvfsd-fuse", true)]
    [InlineData("9p", true)]
    [InlineData("virtiofs", true)]
    [InlineData(null, true)]
    [InlineData("ext4", false)]
    [InlineData("btrfs", false)]
    [InlineData("zfs", false)]
    [InlineData("xfs", false)]
    [InlineData("overlay", false)]
    public void SharedFileSystems(string type, bool shared)
    {
        Assert.Equal(shared, ScanScheduler.IsSharedFileSystem(type));
    }

    [Fact]
    public void LocalFolder_IsWatched_AndScannedOnceChangesSettle()
    {
        ScanScheduler scheduler = Create();
        scheduler.Tick();

        Assert.Equal(ChangeDetection.Watcher, scheduler.GetChangeDetection(_id));
        Assert.Contains(_log.Entries, e => e.Message == "Library \"Books\": watching /library/Books for changes (ext4)");
        FakeFileSystem.FakeWatch watch = _files.Watches[Root];

        watch.Changed();
        Advance(40);
        watch.Changed();
        Advance(40);
        Assert.Empty(_queue.Requests);

        Advance(25);
        Advance(5);
        Assert.Equal(new[] { (_id, "files changed") }, _queue.Requests);
    }

    [Fact]
    public void WatcherProblem_IsLoggedAndScans()
    {
        ScanScheduler scheduler = Create();
        scheduler.Tick();

        _files.Watches[Root].Failed(new InvalidOperationException("buffer overflow"));
        Advance(60);

        Assert.Single(_queue.Requests);
        Assert.Contains(_log.Entries, e => e.Message.Contains("the file watcher reported a problem (buffer overflow)"));
    }

    [Fact]
    public void Share_IsListed_AndScannedWhenAChangeHasSettled()
    {
        _files.FileSystemType = "cifs";
        ScanScheduler scheduler = Create();
        scheduler.Tick();

        Assert.Equal(ChangeDetection.Listing, scheduler.GetChangeDetection(_id));
        Assert.Empty(_files.Watches);
        Assert.Contains(_log.Entries, e => e.Message == "Library \"Books\": cifs detected at /library/Books, falling back to listing change detection (every 60 s)");

        Advance(60);
        Assert.Empty(_queue.Requests);

        // A new book folder appears: the next listing sees it, the one after confirms it settled.
        _files.WriteAllBytes(Root + "/Dune Messiah/Dune Messiah.epub", new byte[1]);
        Advance(60);
        Assert.Empty(_queue.Requests);
        Advance(60);
        Assert.Equal(new[] { (_id, "library folder changed") }, _queue.Requests);
        Advance(60);
        Assert.Single(_queue.Requests);
    }

    [Fact]
    public void Share_NewBookByAKnownAuthor_ChangesTheAuthorFolderDate()
    {
        _files.FileSystemType = "smb3";
        ScanScheduler scheduler = Create();
        scheduler.Tick();

        _files.ModifiedTimes[Root + "/Dune"] = 5000;
        Advance(60);
        Advance(60);

        Assert.Single(_queue.Requests);
    }

    [Fact]
    public void WatcherThatCantStart_FallsBackToListing()
    {
        _files.FailWatch = true;
        ScanScheduler scheduler = Create();
        scheduler.Tick();

        Assert.Equal(ChangeDetection.Listing, scheduler.GetChangeDetection(_id));
        Assert.Contains(_log.Entries, e => e.Message.StartsWith("Library \"Books\": can't watch /library/Books (inotify limit reached)"));
    }

    [Fact]
    public void ScheduledScans_RunEveryInterval_UnlessOff()
    {
        ScanScheduler scheduler = Create(intervalMinutes: 60);
        scheduler.Tick();
        Advance(59 * 60);
        Assert.Empty(_queue.AllRequests);
        Advance(60);
        Assert.Equal(new[] { "scheduled" }, _queue.AllRequests);

        FakeScanQueue other = new FakeScanQueue();
        ScanScheduler off = new ScanScheduler(_libraries, other, _files, new ServerConfig { ScanIntervalMinutes = 0 }, _log, _time);
        off.Tick();
        _time.Advance(TimeSpan.FromDays(1));
        off.Tick();
        Assert.Empty(other.AllRequests);
    }

    [Fact]
    public void LibraryChanges_FollowTheLibraries()
    {
        ScanScheduler scheduler = Create();
        scheduler.Tick();
        FakeFileSystem.FakeWatch first = _files.Watches[Root];

        _libraries.Libraries.Single().RootPath = "/library/Novels";
        _files.Directories.Add("/library/Novels");
        scheduler.LibraryChanged(_id);
        scheduler.Tick();

        Assert.True(first.Disposed);
        Assert.True(_files.Watches.ContainsKey("/library/Novels"));
        Assert.Equal(new[] { (_id, "library added or changed") }, _queue.Requests);

        _libraries.Delete(_id);
        scheduler.LibraryRemoved(_id);
        scheduler.Tick();
        Assert.True(_files.Watches["/library/Novels"].Disposed);
        Assert.Equal(ChangeDetection.None, scheduler.GetChangeDetection(_id));
    }

    [Fact]
    public void ComicsLibraries_AreNotWatched()
    {
        long manga = _libraries.Add(new LibraryData { Name = "Manga", RootPath = "/library/Manga", Type = LibraryType.Comics });
        ScanScheduler scheduler = Create();
        scheduler.Tick();

        Assert.Equal(ChangeDetection.None, scheduler.GetChangeDetection(manga));
    }

    private ScanScheduler _scheduler;

    private ScanScheduler Create(int intervalMinutes = 60)
    {
        _scheduler = new ScanScheduler(_libraries, _queue, _files, new ServerConfig { ScanIntervalMinutes = intervalMinutes }, _log, _time);
        return _scheduler;
    }

    private void Advance(int seconds)
    {
        _time.Advance(TimeSpan.FromSeconds(seconds));
        _scheduler.Tick();
    }
}

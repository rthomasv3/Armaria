using System;
using System.Linq;
using Armaria.Server;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Scanning;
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

        Assert.Contains(_log.Entries, e => e.Message == "Library \"Books\": watching /library/Books for changes (ext4)");
        FakeFileSystem.FakeWatch watch = _files.Watches[Root];

        watch.Changed("Dune Messiah/Dune Messiah.epub");
        Advance(40);
        watch.Changed("Dune Messiah/Dune Messiah.epub");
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

    // Hidden files and folders are never imported, so a change to one is no reason to scan:
    // the uploads' staging folder, a copy tool's temporary file.
    [Fact]
    public void Watcher_IgnoresHiddenFilesAndFolders()
    {
        ScanScheduler scheduler = Create();
        scheduler.Tick();
        FakeFileSystem.FakeWatch watch = _files.Watches[Root];

        watch.Changed(".armaria-uploads");
        watch.Changed(".armaria-uploads/0123abcd.part");
        watch.Changed("Frank Herbert/Dune/.Dune.epub.Xy12ab");
        watch.Changed(".DS_Store");
        Advance(65);
        Assert.Empty(_queue.Requests);

        // The temporary file renamed into place is a visible file.
        watch.Changed("Frank Herbert/Dune/Dune.epub");
        Advance(65);
        Assert.Equal(new[] { (_id, "files changed") }, _queue.Requests);
    }

    [Fact]
    public void Share_IgnoresHiddenFilesAndFolders()
    {
        _files.FileSystemType = "cifs";
        ScanScheduler scheduler = Create();
        scheduler.Tick();

        // An upload being staged, at the root; a hidden file in a folder that's being listed.
        _files.WriteAllBytes(Root + "/.armaria-uploads/0123abcd.part", new byte[1]);
        _files.WriteAllBytes(Root + "/.DS_Store", new byte[1]);
        Advance(60);
        _files.WriteAllBytes(Root + "/.armaria-uploads/0123abcd.part", new byte[2]);
        Advance(60);
        Advance(60);
        Assert.Empty(_queue.Requests);

        _files.WriteAllBytes(Root + "/Dune Messiah/Dune Messiah.epub", new byte[1]);
        Advance(60);
        Advance(60);
        Assert.Single(_queue.Requests);
        _files.WriteAllBytes(Root + "/Dune Messiah/.Dune Messiah.epub.tmp", new byte[1]);
        Advance(60);
        Advance(60);
        Assert.Single(_queue.Requests);
    }

    [Fact]
    public void Share_AFileStillBeingCopied_HoldsTheScanBack()
    {
        _files.FileSystemType = "cifs";
        ScanScheduler scheduler = Create();
        scheduler.Tick();
        string file = Root + "/Dune Messiah/Dune Messiah.epub";

        // The new folder shows in the root's listing; the file growing inside it doesn't.
        _files.WriteAllBytes(file, new byte[1]);
        Advance(60);
        _files.WriteAllBytes(file, new byte[2]);
        Advance(60);
        _files.WriteAllBytes(file, new byte[3]);
        Advance(60);
        Assert.Empty(_queue.Requests);

        Advance(60);
        Assert.Equal(new[] { (_id, "library folder changed") }, _queue.Requests);
    }

    [Fact]
    public void Share_AFileThatChangesAfterTheScan_IsScannedAgain()
    {
        _files.FileSystemType = "cifs";
        ScanScheduler scheduler = Create();
        scheduler.Tick();
        string file = Root + "/Dune Messiah/Dune Messiah.epub";

        _files.WriteAllBytes(file, new byte[1]);
        Advance(60);
        Advance(60);
        Assert.Single(_queue.Requests);

        // A copy that had its full size from the start, and sets the file's date when it ends.
        Advance(60);
        Advance(60);
        _files.ModifiedTimes[file] = 5000;
        Advance(60);
        Assert.Single(_queue.Requests);
        Advance(60);
        Assert.Equal(2, _queue.Requests.Count);
    }

    [Fact]
    public void Share_AFolderThatHasGoneQuiet_IsNoLongerListedInside()
    {
        _files.FileSystemType = "cifs";
        ScanScheduler scheduler = Create();
        scheduler.Tick();
        string file = Root + "/Dune Messiah/Dune Messiah.epub";

        _files.WriteAllBytes(file, new byte[1]);
        Advance(60);
        Advance(60);
        for (int minute = 0; minute < 10; minute++)
        {
            Advance(60);
        }

        _files.ModifiedTimes[file] = 5000;
        Advance(60);
        Advance(60);
        Assert.Single(_queue.Requests);
    }

    [Fact]
    public void Share_ThatGoesAwayAndComesBack_IsScanned_WithoutEveryFolderLookingNew()
    {
        _files.FileSystemType = "cifs";
        ScanScheduler scheduler = Create();
        scheduler.Tick();

        _files.FailList = true;
        Advance(60);
        Advance(60);
        Assert.Single(_queue.Requests);

        _files.FailList = false;
        Advance(60);
        Advance(60);
        Assert.Equal(2, _queue.Requests.Count);

        // Dune was there before, so it isn't listed inside: a change in it goes unseen.
        _files.ModifiedTimes[Root + "/Dune/Dune.epub"] = 5000;
        Advance(60);
        Advance(60);
        Assert.Equal(2, _queue.Requests.Count);
    }

    [Fact]
    public void WatcherThatCantStart_FallsBackToListing()
    {
        _files.FailWatch = true;
        ScanScheduler scheduler = Create();
        scheduler.Tick();

        Assert.Contains(_log.Entries, e => e.Message.StartsWith("Library \"Books\": can't watch /library/Books (inotify limit reached)"));

        _files.WriteAllBytes(Root + "/Dune Messiah/Dune Messiah.epub", new byte[1]);
        Advance(60);
        Advance(60);
        Assert.Equal(new[] { (_id, "library folder changed") }, _queue.Requests);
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
    }

    [Fact]
    public void ComicsLibrary_IsWatched_AndScannedOnceChangesSettle()
    {
        long manga = AddManga();
        ScanScheduler scheduler = Create();
        scheduler.Tick();

        Assert.Contains(_log.Entries, e => e.Message == "Library \"Manga\": watching /library/Manga for changes (ext4)");

        _files.Watches[MangaRoot].Changed("Akira/Akira v02.cbz");
        Advance(65);

        Assert.Equal(new[] { (manga, "files changed") }, _queue.Requests);
    }

    [Fact]
    public void ComicsLibrary_OnAShare_IsListed_AndANewVolumeInASeriesIsFound()
    {
        _files.FileSystemType = "cifs";
        long manga = AddManga();
        ScanScheduler scheduler = Create();
        scheduler.Tick();

        Assert.Empty(_files.Watches);

        // A new volume in a series folder changes that folder's date.
        _files.WriteAllBytes(MangaRoot + "/One Piece/One Piece v02.cbz", new byte[1]);
        _files.ModifiedTimes[MangaRoot + "/One Piece"] = 5000;
        Advance(60);
        Assert.Empty(_queue.Requests);
        Advance(60);

        Assert.Equal(new[] { (manga, "library folder changed") }, _queue.Requests);
    }

    private const string MangaRoot = "/library/Manga";

    private long AddManga()
    {
        _files.WriteAllBytes(MangaRoot + "/One Piece/One Piece v01.cbz", new byte[1]);
        return _libraries.Add(new LibraryData { Name = "Manga", RootPath = MangaRoot, Type = LibraryType.Comics });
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

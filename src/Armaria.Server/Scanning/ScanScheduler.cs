using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Scanning.Models;
using Armaria.Server.Storage;
using Armaria.Server.Storage.Abstractions;

namespace Armaria.Server.Scanning;

// Decides when libraries get scanned, on top of the Scan button:
// - every library once at startup, then every ARMARIA_SCAN_INTERVAL minutes (default 60);
// - on local folders, a file watcher: a scan 60 s after the last change (each change
//   restarts the wait, so a big copy is one scan);
// - on network and FUSE shares, where a watcher can't see changes made from other
//   computers, a listing of the library root every 60 s instead: a new or removed author
//   or book folder changes it, and a scan starts once a listing shows no further change.
// Each library uses the watcher or the listing, never both, chosen from the filesystem
// type of its root and logged once.
public sealed class ScanScheduler : BackgroundService, IChangeMonitor
{
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(5);

    // Filesystem types (or prefixes) where inotify doesn't see other machines' changes.
    private static readonly string[] SharedFileSystems =
    {
        "cifs", "smb", "nfs", "fuse", "9p", "virtiofs", "ceph", "glusterfs", "afs", "davfs", "lustre",
    };

    private readonly object _lock = new object();
    private readonly Dictionary<long, LibraryWatch> _monitors = new Dictionary<long, LibraryWatch>();
    private readonly ILibraryRepository _libraries;
    private readonly IScanQueue _queue;
    private readonly IFileSystem _files;
    private readonly ILogService _log;
    private readonly TimeProvider _time;
    private readonly TimeSpan _interval;
    private bool _dirty = true;
    private DateTimeOffset? _nextScheduled;

    public ScanScheduler(ILibraryRepository libraries, IScanQueue queue, IFileSystem files, ServerConfig config,
        ILogService log, TimeProvider time)
    {
        _libraries = libraries;
        _queue = queue;
        _files = files;
        _log = log;
        _time = time;
        _interval = TimeSpan.FromMinutes(config.ScanIntervalMinutes);
    }

    public static bool IsSharedFileSystem(string type)
    {
        bool shared = type == null;
        foreach (string prefix in SharedFileSystems)
        {
            shared = shared || type.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }
        return shared;
    }

    // Synced straight away (rather than at the next tick), so the library's status shows
    // its change detection as soon as it exists.
    public void LibraryChanged(long libraryId)
    {
        lock (_lock)
        {
            _dirty = false;
            Sync();
        }
        _queue.Request(libraryId, "library added or changed");
    }

    public void LibraryRemoved(long libraryId)
    {
        lock (_lock)
        {
            _dirty = false;
            Sync();
        }
    }

    public ChangeDetection GetChangeDetection(long libraryId)
    {
        lock (_lock)
        {
            return _monitors.TryGetValue(libraryId, out LibraryWatch monitor) ? monitor.Mode : ChangeDetection.None;
        }
    }

    // Everything time-based happens here, every few seconds. Tests call it directly.
    public void Tick()
    {
        DateTimeOffset now = _time.GetUtcNow();
        List<LibraryWatch> monitors;
        lock (_lock)
        {
            if (_dirty)
            {
                _dirty = false;
                Sync();
            }
            monitors = new List<LibraryWatch>(_monitors.Values);
        }

        foreach (LibraryWatch monitor in monitors)
        {
            if (monitor.Mode == ChangeDetection.Watcher)
            {
                CheckWatcher(monitor, now);
            }
            else
            {
                CheckListing(monitor, now);
            }
        }

        if (_interval > TimeSpan.Zero)
        {
            _nextScheduled ??= now + _interval;
            if (now >= _nextScheduled)
            {
                _nextScheduled = now + _interval;
                _queue.RequestAll("scheduled");
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _queue.RequestAll("startup");
        using PeriodicTimer timer = new PeriodicTimer(TickInterval, _time);
        try
        {
            do
            {
                try
                {
                    Tick();
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    _log.Error("Checking libraries for changes failed.", e);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }

    public override void Dispose()
    {
        lock (_lock)
        {
            foreach (LibraryWatch monitor in _monitors.Values)
            {
                monitor.Dispose();
            }
            _monitors.Clear();
        }
        base.Dispose();
    }

    private void CheckWatcher(LibraryWatch monitor, DateTimeOffset now)
    {
        if (monitor.TakeSettled(now))
        {
            _queue.Request(monitor.Library.Id, "files changed");
        }
    }

    // A changed listing waits for one more listing without changes, so a copy in progress
    // isn't scanned halfway.
    private void CheckListing(LibraryWatch monitor, DateTimeOffset now)
    {
        if (now - monitor.LastListedAt >= Settle)
        {
            monitor.LastListedAt = now;
            string listing = ListRoot(monitor.RootPath);
            if (listing != monitor.Listing)
            {
                monitor.Listing = listing;
                monitor.ListingChanged = true;
            }
            else if (monitor.ListingChanged)
            {
                monitor.ListingChanged = false;
                _queue.Request(monitor.Library.Id, "library folder changed");
            }
        }
    }

    // Names, sizes and dates of the root's entries; folder dates change when something is
    // added to, renamed in or removed from them. Null when the root can't be listed.
    private string ListRoot(string root)
    {
        string listing = null;
        try
        {
            StringBuilder builder = new StringBuilder();
            List<string> entries = new List<string>();
            foreach (FileDetails folder in _files.ListDirectories(root))
            {
                entries.Add($"d|{folder.Name}|{folder.ModifiedAt}");
            }
            foreach (FileDetails file in _files.ListFiles(root))
            {
                entries.Add($"f|{file.Name}|{file.SizeBytes}|{file.ModifiedAt}");
            }
            entries.Sort(StringComparer.Ordinal);
            foreach (string entry in entries)
            {
                builder.Append(entry).Append('\n');
            }
            listing = _files.DirectoryExists(root) ? builder.ToString() : null;
        }
        catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
        {
            listing = null;
        }
        return listing;
    }

    // Brings the monitors in line with the libraries: new ones start, removed ones stop, and
    // a changed root starts over. Called under the lock.
    private void Sync()
    {
        Dictionary<long, LibraryData> current = new Dictionary<long, LibraryData>();
        foreach (LibraryData library in _libraries.GetAll())
        {
            if (library.Type == LibraryType.Books)
            {
                current[library.Id] = library;
            }
        }

        foreach (long id in new List<long>(_monitors.Keys))
        {
            if (!current.TryGetValue(id, out LibraryData library) || library.RootPath != _monitors[id].RootPath)
            {
                _monitors[id].Dispose();
                _monitors.Remove(id);
            }
            else
            {
                _monitors[id].Library = library;
            }
        }

        foreach (LibraryData library in current.Values)
        {
            if (!_monitors.ContainsKey(library.Id))
            {
                _monitors[library.Id] = Start(library);
            }
        }
    }

    private LibraryWatch Start(LibraryData library)
    {
        LibraryWatch monitor = new LibraryWatch { Library = library, RootPath = library.RootPath };
        string type = _files.GetFileSystemType(library.RootPath);
        if (IsSharedFileSystem(type))
        {
            _log.Info($"Library \"{library.Name}\": {type ?? "an unknown filesystem"} detected at {library.RootPath}, "
                + $"falling back to listing change detection (every {Settle.TotalSeconds:0} s)");
            StartListing(monitor);
        }
        else
        {
            try
            {
                monitor.Watch = _files.Watch(library.RootPath, () => monitor.Touch(_time.GetUtcNow()), e => WatcherFailed(monitor, e));
                monitor.Mode = ChangeDetection.Watcher;
                _log.Info($"Library \"{library.Name}\": watching {library.RootPath} for changes ({type})");
            }
            catch (Exception e) when (e is System.IO.IOException || e is ArgumentException || e is UnauthorizedAccessException
                || e is PlatformNotSupportedException)
            {
                _log.Warn($"Library \"{library.Name}\": can't watch {library.RootPath} ({e.Message}), "
                    + $"falling back to listing change detection (every {Settle.TotalSeconds:0} s)");
                StartListing(monitor);
            }
        }
        return monitor;
    }

    private void StartListing(LibraryWatch monitor)
    {
        monitor.Mode = ChangeDetection.Listing;
        monitor.Listing = ListRoot(monitor.RootPath);
        monitor.LastListedAt = _time.GetUtcNow();
    }

    // E.g. the event buffer overflowed: changes may have been lost, so scan to be safe.
    private void WatcherFailed(LibraryWatch monitor, Exception e)
    {
        _log.Warn($"Library \"{monitor.Library.Name}\": the file watcher reported a problem ({e?.Message}); scanning to catch up");
        monitor.Touch(_time.GetUtcNow());
    }

    private sealed class LibraryWatch : IDisposable
    {
        private readonly object _lock = new object();
        private DateTimeOffset? _lastChange;

        public LibraryData Library { get; set; }
        // The root it was started on; a different root starts a new watch.
        public string RootPath { get; set; }
        public ChangeDetection Mode { get; set; }
        public IDisposable Watch { get; set; }
        // Listing mode only (touched by the tick only).
        public string Listing { get; set; }
        public bool ListingChanged { get; set; }
        public DateTimeOffset LastListedAt { get; set; }

        // From the watcher's thread.
        public void Touch(DateTimeOffset now)
        {
            lock (_lock)
            {
                _lastChange = now;
            }
        }

        // True once, when changes have stopped for the settle time.
        public bool TakeSettled(DateTimeOffset now)
        {
            bool settled = false;
            lock (_lock)
            {
                if (_lastChange != null && now - _lastChange.Value >= Settle)
                {
                    _lastChange = null;
                    settled = true;
                }
            }
            return settled;
        }

        public void Dispose()
        {
            Watch?.Dispose();
        }
    }
}

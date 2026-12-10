using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Logging.Abstractions;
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
//   A top folder that changed has the files inside it listed too for a while, so a file
//   still being copied into it holds the scan back.
// Each library uses the watcher or the listing, never both, chosen from the filesystem
// type of its root and logged once.
public sealed class ScanScheduler : BackgroundService, IChangeMonitor
{
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(5);
    // How long the files inside a changed top folder go on being listed after their last change.
    public static readonly TimeSpan Quiet = TimeSpan.FromMinutes(10);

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

    // Synced straight away (rather than at the next tick), so the library is watched before
    // its scan starts.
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
            if (monitor.Watch != null)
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
    // isn't scanned halfway. The root's listing can't show a file growing inside a folder,
    // so a top folder that's new or changed has the files inside it listed as well, until
    // they've gone Quiet. That outlasts the scan on purpose: some copies only change the file
    // when they end (the full size from the start, the date set last), and that change then
    // brings a second scan.
    private void CheckListing(LibraryWatch monitor, DateTimeOffset now)
    {
        if (now - monitor.LastListedAt >= Settle)
        {
            monitor.LastListedAt = now;
            RootListing root = ListRoot(monitor.RootPath);
            bool changed = root?.Text != monitor.Listing;
            monitor.Listing = root?.Text;

            // While the root can't be listed, the folders stay as they were last seen, so a
            // share that comes back doesn't make every folder look new.
            if (root != null)
            {
                foreach (KeyValuePair<string, string> folder in root.Folders)
                {
                    if (!monitor.Folders.TryGetValue(folder.Key, out string before) || before != folder.Value)
                    {
                        if (!monitor.Changing.TryGetValue(folder.Key, out ChangingFolder changing))
                        {
                            changing = new ChangingFolder();
                            monitor.Changing[folder.Key] = changing;
                        }
                        changing.ChangedAt = now;
                    }
                }
                monitor.Folders = root.Folders;

                foreach (string name in new List<string>(monitor.Changing.Keys))
                {
                    ChangingFolder changing = monitor.Changing[name];
                    if (!root.Folders.ContainsKey(name))
                    {
                        monitor.Changing.Remove(name);
                    }
                    else
                    {
                        string files = ListTree(Path.Combine(monitor.RootPath, name));
                        if (!changing.Listed || files != changing.Files)
                        {
                            changing.Listed = true;
                            changing.Files = files;
                            changing.ChangedAt = now;
                            changed = true;
                        }
                        else if (now - changing.ChangedAt >= Quiet)
                        {
                            monitor.Changing.Remove(name);
                        }
                    }
                }
            }

            if (changed)
            {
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
    private RootListing ListRoot(string root)
    {
        RootListing listing = null;
        try
        {
            RootListing found = new RootListing();
            List<string> entries = new List<string>();
            foreach (FileDetails folder in _files.ListDirectories(root))
            {
                if (!FileClassifier.IsHidden(folder.Name))
                {
                    string entry = $"d|{folder.Name}|{folder.ModifiedAt}";
                    entries.Add(entry);
                    found.Folders[folder.Name] = entry;
                }
            }
            foreach (FileDetails file in _files.ListFiles(root))
            {
                if (!FileClassifier.IsHidden(file.Name))
                {
                    entries.Add($"f|{file.Name}|{file.SizeBytes}|{file.ModifiedAt}");
                }
            }
            entries.Sort(StringComparer.Ordinal);
            found.Text = string.Join('\n', entries);
            listing = _files.DirectoryExists(root) ? found : null;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            listing = null;
        }
        return listing;
    }

    // Names, sizes and dates of everything under a folder. Null when it can't be listed.
    private string ListTree(string folder)
    {
        string listing = null;
        try
        {
            List<string> entries = new List<string>();
            AddTree(folder, "", entries);
            entries.Sort(StringComparer.Ordinal);
            listing = string.Join('\n', entries);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            listing = null;
        }
        return listing;
    }

    private void AddTree(string folder, string prefix, List<string> entries)
    {
        foreach (FileDetails file in _files.ListFiles(folder))
        {
            if (!FileClassifier.IsHidden(file.Name))
            {
                entries.Add($"f|{prefix}{file.Name}|{file.SizeBytes}|{file.ModifiedAt}");
            }
        }
        foreach (FileDetails child in _files.ListDirectories(folder))
        {
            if (!FileClassifier.IsHidden(child.Name))
            {
                entries.Add($"d|{prefix}{child.Name}|{child.ModifiedAt}");
                AddTree(Path.Combine(folder, child.Name), $"{prefix}{child.Name}/", entries);
            }
        }
    }

    // Brings the monitors in line with the libraries: new ones start, removed ones stop, and
    // a changed root starts over. Called under the lock.
    private void Sync()
    {
        Dictionary<long, LibraryData> current = new Dictionary<long, LibraryData>();
        foreach (LibraryData library in _libraries.GetAll())
        {
            current[library.Id] = library;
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
                monitor.Watch = _files.Watch(library.RootPath, path => Changed(monitor, path), e => WatcherFailed(monitor, e));
                _log.Info($"Library \"{library.Name}\": watching {library.RootPath} for changes ({type})");
            }
            catch (Exception e) when (e is IOException || e is ArgumentException || e is UnauthorizedAccessException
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
        RootListing root = ListRoot(monitor.RootPath);
        monitor.Listing = root?.Text;
        monitor.Folders = root?.Folders ?? monitor.Folders;
        monitor.LastListedAt = _time.GetUtcNow();
    }

    // E.g. the event buffer overflowed: changes may have been lost, so scan to be safe.
    private void WatcherFailed(LibraryWatch monitor, Exception e)
    {
        _log.Warn($"Library \"{monitor.Library.Name}\": the file watcher reported a problem ({e?.Message}); scanning to catch up");
        monitor.Touch(_time.GetUtcNow());
    }

    // Something under a watched library changed. Hidden files and folders (a name starting
    // with ".", at any level: the uploads' staging folder, a tool's temporary file) are never
    // imported, so a change to one isn't a reason to scan. A rename out of a hidden name
    // reports the new, visible path too, and that one counts. A null path (the watcher
    // couldn't say what changed) counts.
    private void Changed(LibraryWatch monitor, string path)
    {
        bool hidden = false;
        if (path != null)
        {
            foreach (string part in path.Split('/', '\\'))
            {
                hidden = hidden || FileClassifier.IsHidden(part);
            }
        }
        if (!hidden)
        {
            monitor.Touch(_time.GetUtcNow());
        }
    }

    private sealed class LibraryWatch : IDisposable
    {
        private readonly object _lock = new object();
        private DateTimeOffset? _lastChange;

        public LibraryData Library { get; set; }
        // The root it was started on; a different root starts a new watch.
        public string RootPath { get; set; }
        // The file watcher; null when the root is listed instead.
        public IDisposable Watch { get; set; }
        // When listing only (touched by the tick only).
        public string Listing { get; set; }
        public bool ListingChanged { get; set; }
        public DateTimeOffset LastListedAt { get; set; }
        // The root's folders as last listed, by name.
        public Dictionary<string, string> Folders { get; set; } = new Dictionary<string, string>();
        // The top folders whose files are being listed too, by name.
        public Dictionary<string, ChangingFolder> Changing { get; } = new Dictionary<string, ChangingFolder>();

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

    private sealed class RootListing
    {
        public string Text { get; set; }
        // Each folder's entry in the listing, by name.
        public Dictionary<string, string> Folders { get; } = new Dictionary<string, string>();
    }

    // A top folder that changed lately.
    private sealed class ChangingFolder
    {
        // False until its files have been listed once.
        public bool Listed { get; set; }
        public string Files { get; set; }
        public DateTimeOffset ChangedAt { get; set; }
    }
}

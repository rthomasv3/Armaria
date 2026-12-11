using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Live;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Scanning.Models;
using Armaria.Server.Services.Abstractions;

namespace Armaria.Server.Scanning;

// A single background worker that takes library ids off the queue and scans them.
public sealed class ScanQueue : BackgroundService, IScanQueue
{
    private readonly object _lock = new object();
    private readonly List<long> _queued = new List<long>();
    // The queued libraries whose scan is a forced one.
    private readonly HashSet<long> _forced = new HashSet<long>();
    private readonly Dictionary<long, LastScan> _lastScans = new Dictionary<long, LastScan>();
    private readonly SemaphoreSlim _wake = new SemaphoreSlim(0);
    private readonly ILibraryRepository _libraries;
    private readonly ILibraryScanner _scanner;
    private readonly ICoverService _covers;
    private readonly ILookupQueue _lookups;
    private readonly ILogService _log;
    private readonly TimeProvider _time;
    private readonly ILiveHints _hints;
    private readonly IUploadService _uploads;
    private long? _scanning;

    // hints hears every change of a library's scan state (queued, scanning, idle), for the
    // live-updates WebSocket. uploads clears out what's been left in the library's upload
    // staging folder for a day, before each scan.
    public ScanQueue(ILibraryRepository libraries, ILibraryScanner scanner, ICoverService covers, ILookupQueue lookups,
        ILogService log, TimeProvider time, ILiveHints hints, IUploadService uploads)
    {
        _hints = hints;
        _uploads = uploads;
        _libraries = libraries;
        _scanner = scanner;
        _covers = covers;
        _lookups = lookups;
        _log = log;
        _time = time;
    }

    public void Request(long libraryId, string reason, bool force = false)
    {
        bool added = false;
        lock (_lock)
        {
            if (!_queued.Contains(libraryId))
            {
                _queued.Add(libraryId);
                added = true;
            }
            if (force)
            {
                _forced.Add(libraryId);
            }
        }
        if (added)
        {
            _log.Debug($"Scan of library {libraryId} queued ({reason})");
            _hints.ScanChanged(libraryId);
            _wake.Release();
        }
    }

    public void RequestAll(string reason)
    {
        foreach (LibraryData library in _libraries.GetAll())
        {
            Request(library.Id, reason);
        }
    }

    public LibraryScanStatus GetStatus(long libraryId)
    {
        LibraryScanStatus status = new LibraryScanStatus();
        lock (_lock)
        {
            status.State = _scanning == libraryId ? ScanState.Scanning
                : _queued.Contains(libraryId) ? ScanState.Queued
                : ScanState.Idle;
            status.LastScan = _lastScans.GetValueOrDefault(libraryId);
        }
        return status;
    }

    // Scans everything queued, including anything queued while it runs, then clears out
    // covers that scans left unused and wakes the metadata lookups (new editions, and a
    // retry of failed ones). The background loop calls this; tests call it directly.
    public void RunQueued(CancellationToken stopping)
    {
        long? next = TakeNext(stopping, out bool force);
        bool scanned = next != null;
        while (next != null)
        {
            RunOne(next.Value, force, stopping);
            next = TakeNext(stopping, out force);
        }
        if (scanned && !stopping.IsCancellationRequested)
        {
            RemoveOrphanCovers();
            _lookups.Wake();
        }
    }

    private void RemoveOrphanCovers()
    {
        try
        {
            int removed = _covers.RemoveOrphans();
            if (removed > 0)
            {
                _log.Info($"Removed {removed} unused covers");
            }
        }
        catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException || e is Microsoft.Data.Sqlite.SqliteException)
        {
            _log.Warn("Removing unused covers failed.", e);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await _wake.WaitAsync(stoppingToken).ConfigureAwait(false);
                await Task.Run(() => RunQueued(stoppingToken), CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down: the scan in progress stops after the file it's on.
        }
    }

    private long? TakeNext(CancellationToken stopping, out bool force)
    {
        long? next = null;
        force = false;
        lock (_lock)
        {
            if (!stopping.IsCancellationRequested && _queued.Count > 0)
            {
                next = _queued[0];
                _queued.RemoveAt(0);
                force = _forced.Remove(next.Value);
            }
            _scanning = next;
        }
        if (next != null)
        {
            _hints.ScanChanged(next.Value);
        }
        return next;
    }

    // The library is read fresh, so a rename or new root since it was queued counts, and a
    // deleted library is simply skipped. A scan that throws is logged, never fatal.
    private void RunOne(long libraryId, bool force, CancellationToken stopping)
    {
        LastScan last = new LastScan { StartedAt = Now() };
        bool ran = false;
        try
        {
            LibraryData library = _libraries.Get(libraryId);
            if (library != null)
            {
                ran = true;
                _uploads.Sweep(library);
                last.Summary = _scanner.Scan(library, stopping, force);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            ran = true;
            last.Error = e.Message;
            _log.Error($"Scanning library {libraryId} failed.", e);
        }

        last.FinishedAt = Now();
        lock (_lock)
        {
            if (ran)
            {
                _lastScans[libraryId] = last;
            }
            else
            {
                _lastScans.Remove(libraryId);
            }
            _scanning = null;
        }
        _hints.ScanChanged(libraryId);
    }

    private long Now()
    {
        return _time.GetUtcNow().ToUnixTimeMilliseconds();
    }
}

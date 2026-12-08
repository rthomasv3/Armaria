using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Live;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Services.Abstractions;

namespace Armaria.Server.Services;

// Makes the three sizes of each new cover, one at a time on one thread (the server runs on
// small VMs), so scans only have to save the original. At startup it queues every cover
// still waiting from before (a shutdown stops it between covers). Until a cover is done,
// the book list shows the title-card placeholder.
public sealed class CoverWorker : BackgroundService, ICoverQueue
{
    private readonly object _lock = new object();
    private readonly Queue<CoverData> _queue = new Queue<CoverData>();
    // Every cover ever queued, so the startup refill and a scan can't queue one twice.
    private readonly HashSet<long> _queued = new HashSet<long>();
    private readonly SemaphoreSlim _wake = new SemaphoreSlim(0);
    private readonly ICoverService _covers;
    private readonly ICoverRepository _rows;
    private readonly ILogService _log;
    private readonly TimeProvider _time;
    private readonly ILiveHints _hints;

    public CoverWorker(ICoverService covers, ICoverRepository rows, ILogService log, TimeProvider time, ILiveHints hints)
    {
        _hints = hints;
        _covers = covers;
        _rows = rows;
        _log = log;
        _time = time;
    }

    public int Waiting
    {
        get
        {
            lock (_lock)
            {
                return _queue.Count;
            }
        }
    }

    public void Enqueue(CoverData cover)
    {
        bool added;
        lock (_lock)
        {
            added = _queued.Add(cover.Id);
            if (added)
            {
                _queue.Enqueue(cover);
            }
        }
        if (added)
        {
            _wake.Release();
        }
    }

    // The covers left waiting by the last run (shutdown or crash).
    public void QueueUnprocessed()
    {
        List<CoverData> waiting = _rows.GetUnprocessed();
        foreach (CoverData cover in waiting)
        {
            Enqueue(cover);
        }
        if (waiting.Count > 0)
        {
            _log.Info($"{waiting.Count} covers still need their sizes made; queued");
        }
    }

    // Works through the queue until it's empty or the server is stopping; the cover in hand
    // is always finished. The background loop calls this; tests call it directly.
    public int ProcessQueued(CancellationToken stopping)
    {
        int done = 0;
        Stopwatch watch = Stopwatch.StartNew();
        CoverData next = TakeNext(stopping);
        while (next != null)
        {
            Process(next);
            done++;
            next = TakeNext(stopping);
        }
        if (done > 0)
        {
            _log.Info($"Made sizes for {done} covers in {watch.Elapsed.TotalSeconds:0.0} s{(stopping.IsCancellationRequested ? "; stopped for shutdown" : "")}");
        }
        return done;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Yield();
            QueueUnprocessed();
            while (!stoppingToken.IsCancellationRequested)
            {
                await _wake.WaitAsync(stoppingToken).ConfigureAwait(false);
                await Task.Run(() => ProcessQueued(stoppingToken), CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down; what's left is found again at the next start.
        }
    }

    private CoverData TakeNext(CancellationToken stopping)
    {
        CoverData next = null;
        lock (_lock)
        {
            if (!stopping.IsCancellationRequested && _queue.Count > 0)
            {
                next = _queue.Dequeue();
            }
        }
        return next;
    }

    // A cover that can't be decoded (or whose original is gone) is deleted, and its book
    // keeps the placeholder. A disk or database error leaves it waiting for the next start.
    private void Process(CoverData cover)
    {
        try
        {
            if (_covers.MakeSizes(cover.PublicId))
            {
                if (_rows.MarkProcessed(cover.Id, _time.GetUtcNow().ToUnixTimeMilliseconds()))
                {
                    // The cards showing the placeholder can show the cover now.
                    _hints.BooksUpdated(_rows.GetBookIds(cover.Id));
                }
                _log.Debug($"Made cover sizes for {cover.PublicId}");
            }
            else
            {
                _rows.Delete(cover.Id);
                _log.Warn($"A cover image couldn't be read ({cover.PublicId}); its book shows the placeholder instead.");
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.Error($"Making the sizes of cover {cover.PublicId} failed; it's tried again at the next start.", e);
        }
    }
}

using System.Collections.Generic;
using System.Threading;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Logging;
using Armaria.Server.Services;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class CoverWorkerTests
{
    private readonly FakeLiveHints _hints = new FakeLiveHints();
    private readonly FakeCoverService _covers = new FakeCoverService();
    private readonly FakeCoverRepository _rows = new FakeCoverRepository();
    private readonly FakeLogService _log = new FakeLogService();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();
    private readonly CoverWorker _worker;

    public CoverWorkerTests()
    {
        _worker = new CoverWorker(_covers, _rows, _log, _time, _hints);
    }

    [Fact]
    public void QueuedCovers_AreMadeInOrder_AndMarkedProcessed()
    {
        _rows.BooksByCover[1] = new List<long> { 7 };
        _worker.Enqueue(Cover(1, "a"));
        _worker.Enqueue(Cover(2, "b"));

        int done = _worker.ProcessQueued(CancellationToken.None);

        Assert.Equal(2, done);
        Assert.Equal(new[] { "a", "b" }, _covers.Made);
        Assert.Equal(new[] { 1L, 2L }, _rows.Processed);
        Assert.Equal(0, _worker.Waiting);
        // The books using each cover hear about it (cover 2 isn't on one).
        Assert.Equal(new HashSet<long> { 7 }, _hints.Updated);
        Assert.Contains(_log.Entries, e => e.Message.StartsWith("Made sizes for 2 covers in "));
    }

    [Fact]
    public void TheSameCover_IsOnlyQueuedOnce()
    {
        _rows.Unprocessed.Add(Cover(1, "a"));
        _worker.QueueUnprocessed();
        _worker.Enqueue(Cover(1, "a"));

        _worker.ProcessQueued(CancellationToken.None);

        Assert.Equal(new[] { "a" }, _covers.Made);
    }

    [Fact]
    public void Startup_QueuesCoversLeftWaiting()
    {
        _rows.Unprocessed.Add(Cover(5, "e"));
        _rows.Unprocessed.Add(Cover(6, "f"));

        _worker.QueueUnprocessed();

        Assert.Equal(2, _worker.Waiting);
        Assert.Contains(_log.Entries, e => e.Message == "2 covers still need their sizes made; queued");
    }

    [Fact]
    public void UnreadableCover_IsDeleted()
    {
        _covers.Unreadable.Add("bad");
        _worker.Enqueue(Cover(3, "bad"));

        _worker.ProcessQueued(CancellationToken.None);

        Assert.Equal(new[] { 3L }, _rows.Deleted);
        Assert.Empty(_rows.Processed);
        Assert.Contains(_log.Entries, e => e.Severity == LogSeverity.Warn && e.Message.Contains("(bad)"));
    }

    [Fact]
    public void DiskError_LeavesTheCoverForTheNextStart_AndCarriesOn()
    {
        _worker.Enqueue(Cover(1, "throw"));
        _worker.Enqueue(Cover(2, "b"));

        _worker.ProcessQueued(CancellationToken.None);

        Assert.Empty(_rows.Deleted);
        Assert.Equal(new[] { 2L }, _rows.Processed);
        Assert.Contains(_log.Entries, e => e.Severity == LogSeverity.Error);
    }

    [Fact]
    public void Shutdown_FinishesTheCoverInHand_ThenStops()
    {
        using CancellationTokenSource stopping = new CancellationTokenSource();
        _covers.During = stopping.Cancel;
        _worker.Enqueue(Cover(1, "a"));
        _worker.Enqueue(Cover(2, "b"));

        _worker.ProcessQueued(stopping.Token);

        Assert.Equal(new[] { 1L }, _rows.Processed);
        Assert.Equal(1, _worker.Waiting);
        Assert.Contains(_log.Entries, e => e.Message.EndsWith("; stopped for shutdown"));
    }

    private static CoverData Cover(long id, string publicId)
    {
        return new CoverData { Id = id, PublicId = publicId, Width = 1, Height = 1 };
    }
}

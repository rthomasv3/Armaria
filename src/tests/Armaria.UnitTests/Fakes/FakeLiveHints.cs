using System.Collections.Generic;
using Armaria.Server.Live;

namespace Armaria.UnitTests.Fakes;

public sealed class FakeLiveHints : ILiveHints
{
    public List<long> ScanHints { get; } = new List<long>();
    public HashSet<long> Added { get; } = new HashSet<long>();
    public HashSet<long> Updated { get; } = new HashSet<long>();
    public HashSet<long> Removed { get; } = new HashSet<long>();
    public int LibraryHints { get; private set; }
    public List<(long UserId, long BookId)> Progress { get; } = new List<(long UserId, long BookId)>();
    // The device each of those named, in the same order (null: none).
    public List<long?> ProgressDevices { get; } = new List<long?>();
    public List<(long UserId, bool Admin)> Accounts { get; } = new List<(long UserId, bool Admin)>();
    public List<long> RemovedDevices { get; } = new List<long>();
    public List<(long UserId, long? KeepSessionId)> EndedSessions { get; } = new List<(long UserId, long? KeepSessionId)>();

    public void ScanChanged(long libraryId)
    {
        ScanHints.Add(libraryId);
    }

    public void BooksAdded(params IEnumerable<long> bookIds)
    {
        Added.UnionWith(bookIds);
    }

    public void BooksUpdated(params IEnumerable<long> bookIds)
    {
        Updated.UnionWith(bookIds);
    }

    public void BooksRemoved(params IEnumerable<long> bookIds)
    {
        Removed.UnionWith(bookIds);
    }

    public void LibrariesChanged()
    {
        LibraryHints++;
    }

    public void ProgressChanged(long userId, long bookId, long? deviceId = null)
    {
        Progress.Add((userId, bookId));
        ProgressDevices.Add(deviceId);
    }

    public void AccountChanged(long userId, bool admin)
    {
        Accounts.Add((userId, admin));
    }

    public void SessionsEnded(long userId, long? keepSessionId = null)
    {
        EndedSessions.Add((userId, keepSessionId));
    }

    public void DeviceRemoved(long deviceId)
    {
        RemovedDevices.Add(deviceId);
    }
}

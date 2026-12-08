using System.Collections.Generic;
using Armaria.Server.Scanning;
using Armaria.Server.Scanning.Models;

namespace Armaria.UnitTests.Fakes;

public sealed class FakeChangeMonitor : IChangeMonitor
{
    public List<long> Changed { get; } = new List<long>();
    public List<long> Removed { get; } = new List<long>();
    public ChangeDetection Detection { get; set; } = ChangeDetection.Watcher;

    public void LibraryChanged(long libraryId)
    {
        Changed.Add(libraryId);
    }

    public void LibraryRemoved(long libraryId)
    {
        Removed.Add(libraryId);
    }

    public ChangeDetection GetChangeDetection(long libraryId)
    {
        return Detection;
    }
}

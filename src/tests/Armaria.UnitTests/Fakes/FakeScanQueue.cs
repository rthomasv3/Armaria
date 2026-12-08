using System.Collections.Generic;
using Armaria.Server.Scanning;
using Armaria.Server.Scanning.Models;

namespace Armaria.UnitTests.Fakes;

public sealed class FakeScanQueue : IScanQueue
{
    public List<(long LibraryId, string Reason)> Requests { get; } = new List<(long, string)>();
    public List<string> AllRequests { get; } = new List<string>();
    public LibraryScanStatus Status { get; set; } = new LibraryScanStatus();

    public void Request(long libraryId, string reason)
    {
        Requests.Add((libraryId, reason));
    }

    public void RequestAll(string reason)
    {
        AllRequests.Add(reason);
    }

    public LibraryScanStatus GetStatus(long libraryId)
    {
        return Status;
    }
}

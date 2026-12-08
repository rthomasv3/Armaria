using System;
using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Scanning;
using Armaria.Server.Scanning.Models;

namespace Armaria.UnitTests.Fakes;

public sealed class FakeLibraryScanner : ILibraryScanner
{
    public List<long> Scanned { get; } = new List<long>();
    // Runs inside Scan, e.g. to queue more scans while one is running.
    public Action<LibraryData> During { get; set; }
    public bool Throw { get; set; }

    public ScanSummary Scan(LibraryData library, System.Threading.CancellationToken stopping)
    {
        Scanned.Add(library.Id);
        During?.Invoke(library);
        if (Throw)
        {
            throw new InvalidOperationException("database is locked");
        }
        return new ScanSummary { Status = WalkStatus.Complete, Added = 2 };
    }
}

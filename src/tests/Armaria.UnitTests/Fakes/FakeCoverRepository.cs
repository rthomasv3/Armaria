using System.Collections.Generic;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;

namespace Armaria.UnitTests.Fakes;

public sealed class FakeCoverRepository : ICoverRepository
{
    public HashSet<string> PublicIds { get; } = new HashSet<string>();
    public int DeleteUnusedCalls { get; private set; }

    public int DeleteUnused()
    {
        DeleteUnusedCalls++;
        return 0;
    }

    public HashSet<string> GetPublicIds()
    {
        return new HashSet<string>(PublicIds);
    }

    public List<CoverData> Unprocessed { get; } = new List<CoverData>();
    public List<long> Processed { get; } = new List<long>();
    public List<long> Deleted { get; } = new List<long>();

    public List<CoverData> GetUnprocessed()
    {
        return new List<CoverData>(Unprocessed);
    }

    public bool MarkProcessed(long coverId, long now)
    {
        Processed.Add(coverId);
        return true;
    }

    // Cover id -> the books whose editions use it.
    public Dictionary<long, List<long>> BooksByCover { get; } = new Dictionary<long, List<long>>();

    public List<long> GetBookIds(long coverId)
    {
        return BooksByCover.GetValueOrDefault(coverId) ?? new List<long>();
    }

    public void Delete(long coverId)
    {
        Deleted.Add(coverId);
    }
}

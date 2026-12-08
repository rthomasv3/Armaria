using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Abstractions;

namespace Armaria.UnitTests.Fakes;

public sealed class FakeCoverQueue : ICoverQueue
{
    public List<CoverData> Queued { get; } = new List<CoverData>();

    public void Enqueue(CoverData cover)
    {
        Queued.Add(cover);
    }
}

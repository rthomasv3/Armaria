using Armaria.Server.Services.Abstractions;

namespace Armaria.UnitTests.Fakes;

public sealed class FakeLookupQueue : ILookupQueue
{
    public int Wakes { get; private set; }

    public void Wake()
    {
        Wakes++;
    }
}

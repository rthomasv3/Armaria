using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.UnitTests.Fakes;

public sealed class FakeSetupService : ISetupService
{
    public bool Required { get; set; } = true;
    public SetupResult NextResult { get; set; }

    public bool IsSetupRequired()
    {
        return Required;
    }

    public void AnnounceIfRequired()
    {
    }

    public SetupResult CompleteSetup(string setupCode, string username, string password, string installId, string deviceName)
    {
        return NextResult;
    }
}

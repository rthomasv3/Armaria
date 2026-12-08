using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// First-run setup: creating the first admin, guarded by a setup code.
public interface ISetupService
{
    // True until the first admin exists.
    bool IsSetupRequired();

    // Logs how to finish setup (including a generated code) while setup is required.
    void AnnounceIfRequired();

    // Creates the first admin and signs them in on this app install.
    SetupResult CompleteSetup(string setupCode, string username, string password, string installId, string deviceName);
}

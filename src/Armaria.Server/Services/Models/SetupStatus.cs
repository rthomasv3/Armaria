namespace Armaria.Server.Services.Models;

public enum SetupStatus
{
    Success,
    // An admin already exists; setup is closed for good.
    AlreadyComplete,
    InvalidSetupCode,
    InvalidUsername,
    InvalidPassword,
    InvalidInstallId,
}

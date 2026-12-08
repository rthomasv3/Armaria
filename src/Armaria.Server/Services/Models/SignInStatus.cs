namespace Armaria.Server.Services.Models;

public enum SignInStatus
{
    Success,
    // Unknown user or wrong password - deliberately not told apart.
    InvalidCredentials,
    InvalidInstallId,
}

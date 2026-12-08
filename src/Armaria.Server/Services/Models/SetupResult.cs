namespace Armaria.Server.Services.Models;

public sealed class SetupResult
{
    public SetupStatus Status { get; set; }
    // The new admin's session. Null unless Success.
    public SignInResult SignIn { get; set; }
}

namespace Armaria.Server.Services.Models;

public sealed class SignInResult
{
    public SignInStatus Status { get; set; }
    // The raw session token; only ever handed to the client, never stored. Null unless Success.
    public string Token { get; set; }
    public AuthenticatedSession Session { get; set; }
}

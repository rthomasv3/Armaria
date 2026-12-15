using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.UnitTests.Fakes;

// Returns whatever SignInResult the test sets, and records what it was asked.
public sealed class FakeSessionService : ISessionService
{
    public SignInResult NextSignIn { get; set; }
    public string LastUsername { get; private set; }
    public string LastInstallId { get; private set; }
    public long? SignedOutSessionId { get; private set; }

    public SignInResult SignIn(string username, string password, string installId, string deviceName)
    {
        LastUsername = username;
        LastInstallId = installId;
        return NextSignIn;
    }

    public SignInResult StartSession(UserData user, string installId, string deviceName)
    {
        LastUsername = user.Username;
        LastInstallId = installId;
        return NextSignIn;
    }

    public AuthenticatedSession Validate(string token)
    {
        return null;
    }

    public bool StillOpen(SessionData session)
    {
        return true;
    }

    public void SignOut(long sessionId)
    {
        SignedOutSessionId = sessionId;
    }
}

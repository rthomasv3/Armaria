using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.UnitTests.Fakes;

// Ready-made signed-in session objects for endpoint tests.
public static class SessionFixtures
{
    public static AuthenticatedSession Admin()
    {
        return new AuthenticatedSession
        {
            Session = new SessionData { Id = 9, UserId = 1, DeviceId = 4, TokenHash = "h", ExpiresAt = 1_800_000_000_000 },
            User = new UserData { Id = 1, Username = "robert", Role = UserRole.Admin },
            Device = new DeviceData { Id = 4, UserId = 1, Name = "Firefox on Linux", Type = DeviceType.App, InstallId = "abc" },
        };
    }

    public static SignInResult SignedIn()
    {
        return new SignInResult { Status = SignInStatus.Success, Token = "the-token", Session = Admin() };
    }
}

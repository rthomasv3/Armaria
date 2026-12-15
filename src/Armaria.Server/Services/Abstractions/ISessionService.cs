using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

public interface ISessionService
{
    // Checks the password, then starts a session on the app device for this install ID.
    SignInResult SignIn(string username, string password, string installId, string deviceName);

    // Starts a session for a user whose credentials were already checked (first-admin setup).
    // Creates the app device on first use; ends any earlier session on that device.
    SignInResult StartSession(UserData user, string installId, string deviceName);

    // The session for this raw token, or null when unknown or expired. Slides the expiry
    // forward at most once a day.
    AuthenticatedSession Validate(string token);

    // False once the session has been ended: signed out, its device removed, its user
    // deleted, or their password reset or changed elsewhere.
    bool StillOpen(SessionData session);

    void SignOut(long sessionId);
}

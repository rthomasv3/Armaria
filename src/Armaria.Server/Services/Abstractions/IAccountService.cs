using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// The signed-in user's own account (Settings -> Account).
public interface IAccountService
{
    // Checks the current password, stores the new one, and ends every other session of
    // the user; the session it was made from stays signed in. Device passwords are separate
    // credentials and keep working. signedOut is how many sessions ended.
    PasswordChangeStatus ChangePassword(UserData user, long currentSessionId, string currentPassword, string newPassword,
        out int signedOut);
}

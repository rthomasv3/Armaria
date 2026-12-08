using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Live;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

// The signed-in user's own account (Settings -> Account). A password change signs out every
// other session.
public sealed class AccountService : IAccountService
{
    private readonly IUserRepository _users;
    private readonly ISessionRepository _sessions;
    private readonly IPasswordHasher _hasher;
    private readonly ILiveHints _hints;

    public AccountService(IUserRepository users, ISessionRepository sessions, IPasswordHasher hasher, ILiveHints hints)
    {
        _users = users;
        _sessions = sessions;
        _hasher = hasher;
        _hints = hints;
    }

    public PasswordChangeStatus ChangePassword(UserData user, long currentSessionId, string currentPassword, string newPassword,
        out int signedOut)
    {
        signedOut = 0;
        PasswordChangeStatus status;
        // Checked before the new password's rules, so a wrong guess learns nothing else.
        bool usable = currentPassword != null && currentPassword.Length <= AccountRules.MaxPasswordLength;
        if (!usable || _hasher.Verify(currentPassword, user.PasswordHash) == PasswordVerification.Failed)
        {
            status = PasswordChangeStatus.WrongPassword;
        }
        else if (!AccountRules.IsValidPassword(newPassword))
        {
            status = PasswordChangeStatus.InvalidPassword;
        }
        else
        {
            user.PasswordHash = _hasher.Hash(newPassword);
            _users.UpdatePasswordHash(user.Id, user.PasswordHash);
            signedOut = _sessions.DeleteForUserExcept(user.Id, currentSessionId);
            _hints.SessionsEnded(user.Id, currentSessionId);
            status = PasswordChangeStatus.Success;
        }
        return status;
    }
}

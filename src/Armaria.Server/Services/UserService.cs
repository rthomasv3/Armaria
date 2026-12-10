using System.Collections.Generic;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Live;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

// Admins managing users. A change reaches the user's
// open apps at once: a rename, a role change, the upload switch or which libraries they see
// through an "account" hint, an ended session by closing its live connection.
public sealed class UserService : IUserService
{
    private readonly IUserRepository _users;
    private readonly ISessionRepository _sessions;
    private readonly IPasswordHasher _hasher;
    private readonly ILiveHints _hints;
    private readonly IDeviceSignInService _deviceSignIn;
    private readonly ILibraryRepository _libraries;

    public UserService(IUserRepository users, ISessionRepository sessions, IPasswordHasher hasher, ILiveHints hints,
        IDeviceSignInService deviceSignIn, ILibraryRepository libraries)
    {
        _libraries = libraries;
        _users = users;
        _sessions = sessions;
        _hasher = hasher;
        _hints = hints;
        _deviceSignIn = deviceSignIn;
    }

    public List<UserSummaryData> ListUsers()
    {
        return _users.List();
    }

    public UserSummaryData GetUser(long id)
    {
        return _users.GetSummary(id);
    }

    public UserResult AddUser(string username, string password, UserRole role, bool canUpload = false, bool allLibraries = true,
        List<long> libraryIds = null)
    {
        UserResult result = new UserResult();
        string normalized = AccountRules.NormalizeUsername(username);
        if (normalized == null)
        {
            result.Status = UserStatus.InvalidUsername;
        }
        else if (!AccountRules.IsValidPassword(password))
        {
            result.Status = UserStatus.InvalidPassword;
        }
        else if (_users.GetByUsername(normalized) != null)
        {
            result.Status = UserStatus.UsernameTaken;
        }
        else if (!LibrariesExist(libraryIds))
        {
            result.Status = UserStatus.InvalidLibrary;
        }
        else
        {
            long id = _users.Add(new UserData
            {
                Username = normalized,
                PasswordHash = _hasher.Hash(password),
                Role = role,
                CanUpload = canUpload,
                AllLibraries = allLibraries,
            }, libraryIds);
            result.Status = UserStatus.Success;
            result.User = _users.GetSummary(id);
        }
        return result;
    }

    public UserResult UpdateUser(UserData admin, long id, string username, UserRole role, bool? canUpload = null, bool? allLibraries = null,
        List<long> libraryIds = null)
    {
        UserResult result = new UserResult();
        UserData user = _users.Get(id);
        string normalized = AccountRules.NormalizeUsername(username);
        UserData sameName = normalized == null ? null : _users.GetByUsername(normalized);
        if (user == null)
        {
            result.Status = UserStatus.NotFound;
        }
        else if (user.Id == admin.Id && role != user.Role)
        {
            result.Status = UserStatus.OwnAccount;
        }
        else if (normalized == null)
        {
            result.Status = UserStatus.InvalidUsername;
        }
        else if (sameName != null && sameName.Id != id)
        {
            result.Status = UserStatus.UsernameTaken;
        }
        else if (!LibrariesExist(libraryIds))
        {
            result.Status = UserStatus.InvalidLibrary;
        }
        else
        {
            // E-readers sign in with the username, and their remembered sign-ins hold the role.
            bool signInChanged = normalized != user.Username || role != user.Role;
            bool upload = canUpload ?? user.CanUpload;
            bool uploadChanged = upload != user.CanUpload;
            bool everyLibrary = allLibraries ?? user.AllLibraries;
            bool librariesChanged = everyLibrary != user.AllLibraries
                || (libraryIds != null && !new HashSet<long>(libraryIds).SetEquals(_users.GetSummary(id).LibraryIds));
            if (!_users.Update(id, normalized, role, upload, everyLibrary, libraryIds))
            {
                result.Status = _users.Get(id) == null ? UserStatus.NotFound : UserStatus.LastAdmin;
            }
            else
            {
                result.Status = UserStatus.Success;
                result.User = _users.GetSummary(id);
                if (signInChanged)
                {
                    _deviceSignIn.ForgetUser(id);
                }
                if (signInChanged || uploadChanged || librariesChanged)
                {
                    _hints.AccountChanged(id, role == UserRole.Admin);
                }
            }
        }
        return result;
    }

    // Every library named exists (none named: nothing to check).
    private bool LibrariesExist(List<long> libraryIds)
    {
        bool exist = true;
        if (libraryIds != null)
        {
            foreach (long libraryId in libraryIds)
            {
                exist = exist && _libraries.Get(libraryId) != null;
            }
        }
        return exist;
    }

    public UserResult ResetPassword(UserData admin, long id, string password, out int signedOut)
    {
        signedOut = 0;
        UserResult result = new UserResult();
        UserData user = _users.Get(id);
        if (user == null)
        {
            result.Status = UserStatus.NotFound;
        }
        else if (user.Id == admin.Id)
        {
            result.Status = UserStatus.OwnAccount;
        }
        else if (!AccountRules.IsValidPassword(password))
        {
            result.Status = UserStatus.InvalidPassword;
        }
        else
        {
            _users.UpdatePasswordHash(id, _hasher.Hash(password));
            signedOut = _sessions.DeleteForUser(id);
            _hints.SessionsEnded(id);
            result.Status = UserStatus.Success;
            result.User = _users.GetSummary(id);
        }
        return result;
    }

    public UserStatus DeleteUser(UserData admin, long id)
    {
        UserStatus status;
        UserData user = _users.Get(id);
        if (user == null)
        {
            status = UserStatus.NotFound;
        }
        else if (user.Id == admin.Id)
        {
            status = UserStatus.OwnAccount;
        }
        else if (!_users.Delete(id))
        {
            status = _users.Get(id) == null ? UserStatus.NotFound : UserStatus.LastAdmin;
        }
        else
        {
            _deviceSignIn.ForgetUser(id);
            _hints.SessionsEnded(id);
            status = UserStatus.Success;
        }
        return status;
    }
}

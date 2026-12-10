using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// Admins managing users (Settings -> Users).
// `admin` is the signed-in admin doing it: nobody changes their own role, resets their own
// password here or deletes themselves, so there's always an admin.
public interface IUserService
{
    List<UserSummaryData> ListUsers();

    // Null when there's no such user.
    UserSummaryData GetUser(long id);

    // canUpload is the upload switch (admins may upload whatever it says). allLibraries is
    // whether they see every library; when it's off they see the ones in libraryIds
    // (admins see every library whatever these say).
    UserResult AddUser(string username, string password, UserRole role, bool canUpload = false, bool allLibraries = true,
        List<long> libraryIds = null);

    // Renames the user and sets their role (their own role stays as it is). canUpload,
    // allLibraries and libraryIds each change only when given (null leaves it as it is);
    // libraryIds replaces the ticked libraries.
    UserResult UpdateUser(UserData admin, long id, string username, UserRole role, bool? canUpload = null, bool? allLibraries = null,
        List<long> libraryIds = null);

    // Sets a new password and ends every session of the user; device passwords stay.
    UserResult ResetPassword(UserData admin, long id, string password, out int signedOut);

    // Deletes the user and everything that's theirs (sessions, devices, progress, bookmarks,
    // reading settings).
    UserStatus DeleteUser(UserData admin, long id);
}

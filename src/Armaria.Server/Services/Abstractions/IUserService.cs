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

    // canUpload is the upload switch (admins may upload whatever it says).
    UserResult AddUser(string username, string password, UserRole role, bool canUpload = false);

    // Renames the user and sets their role (their own role stays as it is) and, unless
    // canUpload is null, the upload switch.
    UserResult UpdateUser(UserData admin, long id, string username, UserRole role, bool? canUpload = null);

    // Sets a new password and ends every session of the user; device passwords stay.
    UserResult ResetPassword(UserData admin, long id, string password, out int signedOut);

    // Deletes the user and everything that's theirs (sessions, devices, progress, bookmarks,
    // reading settings).
    UserStatus DeleteUser(UserData admin, long id);
}

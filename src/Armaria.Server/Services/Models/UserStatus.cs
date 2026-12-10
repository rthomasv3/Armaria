namespace Armaria.Server.Services.Models;

public enum UserStatus
{
    Success,
    NotFound,
    // Empty after trimming, over 64 characters, or with control characters.
    InvalidUsername,
    // Another user has it (ignoring case).
    UsernameTaken,
    // Outside 8-1024 characters.
    InvalidPassword,
    // An admin can't change their own role, reset their own password here (Account does
    // that) or delete themselves.
    OwnAccount,
    // It would leave no admin (two admins demoting or deleting each other at once).
    LastAdmin,
    // A library to tick that doesn't exist.
    InvalidLibrary,
}

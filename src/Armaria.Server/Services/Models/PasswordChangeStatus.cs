namespace Armaria.Server.Services.Models;

public enum PasswordChangeStatus
{
    Success,
    // The current password given isn't the user's.
    WrongPassword,
    // The new one breaks the password rules (8-1024 characters).
    InvalidPassword,
}

namespace Armaria.Server.Services.Models;

public enum PasswordVerification
{
    Failed,
    Success,
    // Correct, but stored with older parameters: hash it again with the current ones.
    SuccessRehashNeeded,
}

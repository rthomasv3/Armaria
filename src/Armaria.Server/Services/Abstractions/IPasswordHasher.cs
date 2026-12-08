using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

public interface IPasswordHasher
{
    // A self-describing PHC string with a fresh random salt.
    string Hash(string password);

    // Constant-time check. A malformed or unknown stored format is Failed, never an exception.
    PasswordVerification Verify(string password, string storedHash);
}

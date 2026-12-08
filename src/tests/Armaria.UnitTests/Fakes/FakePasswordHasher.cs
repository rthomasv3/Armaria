using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.UnitTests.Fakes;

// Readable, instant "hashes": "fake$<version>$<password>". Stored hashes with a lower
// version than CurrentVersion verify as SuccessRehashNeeded.
public sealed class FakePasswordHasher : IPasswordHasher
{
    public int CurrentVersion { get; set; } = 2;
    public int HashCalls { get; private set; }
    public int VerifyCalls { get; private set; }

    public string Hash(string password)
    {
        HashCalls++;
        return $"fake${CurrentVersion}${password}";
    }

    public PasswordVerification Verify(string password, string storedHash)
    {
        VerifyCalls++;
        PasswordVerification result = PasswordVerification.Failed;
        string[] parts = storedHash.Split('$', 3);
        if (parts.Length == 3 && parts[0] == "fake" && parts[2] == password)
        {
            result = int.Parse(parts[1]) < CurrentVersion ? PasswordVerification.SuccessRehashNeeded : PasswordVerification.Success;
        }
        return result;
    }
}

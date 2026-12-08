using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

// PBKDF2-HMAC-SHA256 stored as a PHC string: $pbkdf2-sha256$i=600000$<salt>$<hash>
// (salt and hash in unpadded base64). The parameters travel with each hash, so the
// iteration count can rise - or the algorithm move to Argon2id - without a migration:
// Verify reports SuccessRehashNeeded and the caller stores a fresh hash.
public sealed class PasswordHasher : IPasswordHasher
{
    // OWASP's current recommendation for PBKDF2-HMAC-SHA256.
    public const int DefaultIterations = 600_000;

    private const string Prefix = "$pbkdf2-sha256$";
    private const int SaltBytes = 16;
    private const int HashBytes = 32;

    private readonly int _iterations;

    public PasswordHasher(int iterations)
    {
        _iterations = iterations;
    }

    public string Hash(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltBytes);
        byte[] hash = Derive(password, salt, _iterations);
        return $"{Prefix}i={_iterations}${ToBase64(salt)}${ToBase64(hash)}";
    }

    public PasswordVerification Verify(string password, string storedHash)
    {
        PasswordVerification result = PasswordVerification.Failed;
        if (TryParse(storedHash, out int iterations, out byte[] salt, out byte[] expected))
        {
            byte[] actual = Derive(password, salt, iterations);
            if (CryptographicOperations.FixedTimeEquals(actual, expected))
            {
                result = iterations < _iterations ? PasswordVerification.SuccessRehashNeeded : PasswordVerification.Success;
            }
        }
        return result;
    }

    private static byte[] Derive(string password, byte[] salt, int iterations)
    {
        return Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA256, HashBytes);
    }

    private static bool TryParse(string stored, out int iterations, out byte[] salt, out byte[] hash)
    {
        iterations = 0;
        salt = null;
        hash = null;
        bool parsed = false;

        // "$pbkdf2-sha256$i=600000$salt$hash" splits to ["", "pbkdf2-sha256", "i=600000", salt, hash].
        string[] parts = stored == null ? Array.Empty<string>() : stored.Split('$');
        if (stored != null && stored.StartsWith(Prefix, StringComparison.Ordinal) && parts.Length == 5
            && parts[2].StartsWith("i=", StringComparison.Ordinal)
            && int.TryParse(parts[2].AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out iterations)
            && iterations > 0)
        {
            salt = FromBase64(parts[3]);
            hash = FromBase64(parts[4]);
            parsed = salt != null && hash != null && hash.Length == HashBytes;
        }
        return parsed;
    }

    // PHC strings use standard base64 without padding.
    private static string ToBase64(byte[] bytes)
    {
        return Convert.ToBase64String(bytes).TrimEnd('=');
    }

    private static byte[] FromBase64(string text)
    {
        byte[] bytes = null;
        string padded = text.PadRight(text.Length + ((4 - (text.Length % 4)) % 4), '=');
        try
        {
            bytes = Convert.FromBase64String(padded);
        }
        catch (FormatException)
        {
            bytes = null;
        }
        return bytes;
    }
}

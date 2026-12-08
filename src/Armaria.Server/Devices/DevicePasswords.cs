using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace Armaria.Server.Devices;

// E-reader passwords: four random lowercase words from the
// EFF large diceware list, separated by spaces ("maple orbit crisp lunar"), easy to type on
// an e-reader keyboard: no symbols, no capitals, no hyphens (the list's four hyphenated words
// are left out, leaving 7,772: about 51.7 bits, plenty for a password only guessable online).
// What's stored is a slow hash of the MD5 key: KOReader's sync sends md5(password) as
// x-auth-key, and an OPDS app's Basic password is turned into the same key, so one stored
// value checks both.
public static class DevicePasswords
{
    public const int WordCount = 4;

    private static readonly Lazy<string[]> Words = new Lazy<string[]>(LoadWords);

    public static int ListLength => Words.Value.Length;

    public static string Generate()
    {
        string[] words = Words.Value;
        string[] picked = new string[WordCount];
        for (int i = 0; i < WordCount; i++)
        {
            picked[i] = words[RandomNumberGenerator.GetInt32(words.Length)];
        }
        return string.Join(' ', picked);
    }

    // KOReader's key for a password: the lowercase hex MD5 of its UTF-8 bytes.
    public static string Key(string password)
    {
        return Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(password)));
    }

    private static string[] LoadWords()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("device-password-words.txt")
            ?? throw new InvalidOperationException("The device password word list isn't built into the server.");
        using StreamReader reader = new StreamReader(stream, Encoding.ASCII);
        List<string> words = new List<string>();
        string line;
        while ((line = reader.ReadLine()) != null)
        {
            line = line.Trim();
            if (line.Length > 0)
            {
                words.Add(line);
            }
        }
        return words.ToArray();
    }
}

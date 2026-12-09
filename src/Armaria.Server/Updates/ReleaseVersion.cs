using System;
using System.Globalization;

namespace Armaria.Server.Updates;

// A version as releases and builds write it: "1.2.0", a pre-release's "1.2.0-rc.1", and
// either with a build's "+<commit>" (which is ignored). Ordered as Semantic Versioning
// orders them: by the three numbers, then a pre-release before its own release, then the
// pre-release's dot-separated parts (numbers by value and before words, words by character).
public sealed class ReleaseVersion : IComparable<ReleaseVersion>
{
    private readonly string[] _preRelease;

    private ReleaseVersion(int major, int minor, int patch, string[] preRelease)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        _preRelease = preRelease;
    }

    public int Major { get; }
    public int Minor { get; }
    public int Patch { get; }
    public bool IsPreRelease => _preRelease.Length > 0;

    // Null when the text isn't a version. A release tag's leading "v" is allowed.
    public static ReleaseVersion Parse(string text)
    {
        ReleaseVersion version = null;
        string rest = (text ?? "").Trim();
        if (rest.StartsWith('v') || rest.StartsWith('V'))
        {
            rest = rest.Substring(1);
        }
        int plus = rest.IndexOf('+');
        if (plus >= 0)
        {
            rest = rest.Substring(0, plus);
        }
        int dash = rest.IndexOf('-');
        string core = dash < 0 ? rest : rest.Substring(0, dash);
        string[] preRelease = dash < 0 ? Array.Empty<string>() : rest.Substring(dash + 1).Split('.');
        string[] numbers = core.Split('.');

        bool valid = numbers.Length == 3;
        foreach (string part in preRelease)
        {
            valid = valid && IsPreReleasePart(part);
        }
        if (valid
            && TryNumber(numbers[0], out int major)
            && TryNumber(numbers[1], out int minor)
            && TryNumber(numbers[2], out int patch))
        {
            version = new ReleaseVersion(major, minor, patch, preRelease);
        }
        return version;
    }

    public int CompareTo(ReleaseVersion other)
    {
        int result = 1;
        if (other != null)
        {
            result = Major.CompareTo(other.Major);
            result = result != 0 ? result : Minor.CompareTo(other.Minor);
            result = result != 0 ? result : Patch.CompareTo(other.Patch);
            if (result == 0 && IsPreRelease != other.IsPreRelease)
            {
                result = IsPreRelease ? -1 : 1;
            }
            for (int i = 0; result == 0 && i < Math.Max(_preRelease.Length, other._preRelease.Length); i++)
            {
                // The one with parts left over is the later one ("rc.1" < "rc.1.1").
                result = i >= _preRelease.Length ? -1
                    : i >= other._preRelease.Length ? 1
                    : ComparePart(_preRelease[i], other._preRelease[i]);
            }
        }
        return result;
    }

    public override string ToString()
    {
        string text = $"{Major}.{Minor}.{Patch}";
        return IsPreRelease ? $"{text}-{string.Join('.', _preRelease)}" : text;
    }

    private static int ComparePart(string left, string right)
    {
        bool leftIsNumber = TryNumber(left, out int leftNumber);
        bool rightIsNumber = TryNumber(right, out int rightNumber);
        int result;
        if (leftIsNumber && rightIsNumber)
        {
            result = leftNumber.CompareTo(rightNumber);
        }
        else if (leftIsNumber != rightIsNumber)
        {
            result = leftIsNumber ? -1 : 1;
        }
        else
        {
            result = Math.Sign(string.CompareOrdinal(left, right));
        }
        return result;
    }

    private static bool TryNumber(string text, out int number)
    {
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }

    private static bool IsPreReleasePart(string part)
    {
        bool valid = part.Length > 0;
        foreach (char c in part)
        {
            valid = valid && (char.IsAsciiLetterOrDigit(c) || c == '-');
        }
        return valid;
    }
}

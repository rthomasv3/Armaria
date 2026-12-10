using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Scanning;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

// The names Armaria gives an uploaded file and its folders, following the same conventions
// the scanner reads (BookGrouper, ComicNaming):
//   Books:   Frank Herbert/Dune/Dune.epub, Dune/Dune - Illustrated.epub
//   Comics:  One Piece/One Piece v03.cbz, One Piece ch012, Batman #005, Berserk v01 - Color
// Names are made safe for any share: nothing Windows or SMB refuses, nothing hidden.
public static partial class UploadNaming
{
    // UTF-8 bytes of one name. A file's name is at most a title, " - ", an edition and an
    // extension: under the 255 bytes most filesystems allow.
    public const int MaxNameBytes = 180;
    public const int MaxEditionBytes = 60;
    public const int MaxNumberLength = 10;

    private const string Forbidden = "\\/:*?\"<>|";

    // A name as typed, made usable as a file or folder name: characters a share can refuse
    // become spaces, runs of spaces become one, and it neither starts with a dot (hidden,
    // which the scanner skips) nor ends with a dot or space (which Windows drops). Empty when
    // nothing usable is left.
    public static string SafeName(string name, int maxBytes = MaxNameBytes)
    {
        StringBuilder cleaned = new StringBuilder();
        foreach (char c in name ?? "")
        {
            bool space = char.IsWhiteSpace(c) || char.IsControl(c) || Forbidden.Contains(c);
            if (!space)
            {
                cleaned.Append(c);
            }
            else if (cleaned.Length > 0 && cleaned[^1] != ' ')
            {
                cleaned.Append(' ');
            }
        }
        string safe = Trim(cleaned.ToString());
        if (Encoding.UTF8.GetByteCount(safe) > maxBytes)
        {
            safe = Trim(Shorten(safe, maxBytes));
        }
        return safe;
    }

    // A series name as a folder name. The Comics convention reads an underscore as a space,
    // so it's written as one: the name typed is the name the scanner reads back.
    public static string SafeSeriesName(string name)
    {
        return SafeName((name ?? "").Replace('_', ' '));
    }

    // "Dune.epub", or "Dune - Illustrated.epub" for a named edition.
    public static string BookFileName(string folderName, string edition, FileFormat format)
    {
        return folderName + EditionSuffix(edition) + Extension(format);
    }

    // "One Piece v03.cbz", "One Piece ch012.cbz", "Batman #005.cbz", "Berserk v01 - Color.cbz";
    // without a number just "Watchmen.cbz", which the convention reads as all title, so there
    // an edition has nowhere to go.
    public static string ComicFileName(string folderName, UploadComicKind kind, string number, string edition, FileFormat format)
    {
        string name = kind == UploadComicKind.None
            ? folderName
            : folderName + " " + Marker(kind, number) + EditionSuffix(edition);
        return name + Extension(format);
    }

    // ".epub": the extension of what the file really is, whatever it was called.
    public static string Extension(FileFormat format)
    {
        return "." + format.ToString().ToLowerInvariant();
    }

    // A plain number as the naming convention reads one: "3", "003", "10.5".
    public static bool IsNumber(string text)
    {
        return text != null && text.Length <= MaxNumberLength && NumberPattern().IsMatch(text);
    }

    // "3", "10.5": how a number is shown and filled into a field.
    public static string NumberText(double number)
    {
        return number.ToString("0.######", CultureInfo.InvariantCulture);
    }

    // Null for no edition: empty, or the usual one by its name.
    public static string EditionOrNull(string edition)
    {
        string safe = SafeName(edition, MaxEditionBytes);
        return safe.Length == 0 || string.Equals(safe, FileClassifier.StandardEdition, StringComparison.OrdinalIgnoreCase) ? null : safe;
    }

    // v03, ch012, #005: zero-padded so files sort in reading order; decimals kept (v10.5).
    private static string Marker(UploadComicKind kind, string number)
    {
        string text = NumberText(double.Parse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture));
        int dot = text.IndexOf('.');
        string whole = dot < 0 ? text : text.Substring(0, dot);
        string rest = dot < 0 ? "" : text.Substring(dot);
        string marker = kind switch
        {
            UploadComicKind.Volume => "v" + whole.PadLeft(2, '0'),
            UploadComicKind.Chapter => "ch" + whole.PadLeft(3, '0'),
            _ => "#" + whole.PadLeft(3, '0'),
        };
        return marker + rest;
    }

    private static string EditionSuffix(string edition)
    {
        return edition == null ? "" : " - " + edition;
    }

    private static string Trim(string name)
    {
        return name.TrimStart(' ', '.').TrimEnd(' ', '.');
    }

    // The longest start of the name within the byte limit, never half of a character pair.
    private static string Shorten(string name, int maxBytes)
    {
        int length = 0;
        int bytes = 0;
        bool fits = true;
        while (fits && length < name.Length)
        {
            int step = char.IsHighSurrogate(name[length]) && length + 1 < name.Length ? 2 : 1;
            bytes += Encoding.UTF8.GetByteCount(name.AsSpan(length, step));
            fits = bytes <= maxBytes;
            length += fits ? step : 0;
        }
        return name.Substring(0, length);
    }

    [GeneratedRegex(@"^[0-9]+(?:\.[0-9]+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();
}

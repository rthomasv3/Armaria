using System;
using System.Globalization;
using System.Text.RegularExpressions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats.Models;
using Armaria.Server.Scanning.Models;

namespace Armaria.Server.Scanning;

// The documented naming convention for Comics libraries, applied strictly (Jellyfin-style):
// names that don't follow it aren't guessed at.
//
// Folders, under the library root:
//   Series/file                       the Standard series edition
//   Series/Edition/file               another series edition (a folder named Standard is Standard)
//   Series/Vol 01/file                a volume folder: Vol 01, Vol. 01, Volume 1, v01, "One Piece v01"
//   Series/Edition/Vol 01/file        both
//   file                              loose at the root: a series named from ComicInfo Series, else
//                                     the text before the marker, else the whole file name
// Anything deeper or shaped differently doesn't follow the convention (Problem is set).
//
// File names (case-insensitive; the markers must start a word):
//   Berserk v01, Vol 01, Vol. 01, Volume 01     volume 1
//   One Piece ch001, Ch. 001, Chapter 001, c001 chapter 1
//   One Piece v01 ch001                         volume 1, chapter 1
//   Batman #001                                 issue 1, kept as the volume number
//   v000, v10.5, ch10.5, #0                     zero and decimals
//   Berserk v01 - Color                         volume 1, volume-level edition "Color"
// Underscores count as spaces everywhere in the path (One_Piece_v01, Vol_01), as Jellyfin treats
// them as separators; dots stay literal (decimals, "Vol. 01", "Dr. Stone").
// The marker (and any edition suffix) must end the name: there are no bare trailing numbers,
// so "Batman 001" and "Berserk v01 (2003)" have no number and go in Specials. Text after
// " - " is always an edition, so chapter titles can't go in file names. A name with no marker
// is all title: " - " in it is just text.
//
// Numbers come from the path first: the file name, then a volume folder. ComicInfo's Volume and
// Number are only used when the path gives no number at all (tagging tools put the volume in
// Number as often as the chapter), Volume as the volume and Number as the chapter. With neither,
// the book is a Special.
public static partial class ComicNaming
{
    private const string EditionSeparator = " - ";

    public static ComicName Parse(string relativePath, ComicInfoNames info)
    {
        string[] parts = relativePath.Split('/');
        for (int i = 0; i < parts.Length; i++)
        {
            string part = i == parts.Length - 1 ? FileClassifier.WithoutExtension(parts[i]) : parts[i];
            parts[i] = part.Replace('_', ' ').Trim();
        }
        int folders = parts.Length - 1;
        ComicName name = new ComicName
        {
            SeriesEdition = FileClassifier.StandardEdition,
            Edition = FileClassifier.StandardEdition,
        };
        double? folderVolume = null;

        if (folders == 1)
        {
            name.Series = parts[0];
        }
        else if (folders == 2)
        {
            name.Series = parts[0];
            if (VolumeFolder(parts[1], out double volume))
            {
                folderVolume = volume;
            }
            else
            {
                name.SeriesEdition = EditionName(parts[1]);
            }
        }
        else if (folders == 3)
        {
            if (!VolumeFolder(parts[1], out _) && VolumeFolder(parts[2], out double volume))
            {
                name.Series = parts[0];
                name.SeriesEdition = EditionName(parts[1]);
                folderVolume = volume;
            }
            else
            {
                name.Problem = "Only a volume folder (Vol 01) can go inside a series edition folder: Series/Edition/Vol 01/file.";
            }
        }
        else if (folders > 3)
        {
            name.Problem = "Too many folders for the Comics naming convention: at most Series/Edition/Vol 01/file.";
        }

        if (name.Problem == null)
        {
            ReadFileName(name, parts[^1], folders == 0, folderVolume, info);
        }
        else
        {
            name.SeriesEdition = null;
            name.Edition = null;
        }
        return name;
    }

    private static void ReadFileName(ComicName name, string stem, bool loose, double? folderVolume, ComicInfoNames info)
    {
        string prefix = "";
        name.TitleHint = stem;
        Match match = FileNamePattern().Match(stem);
        if (match.Success)
        {
            prefix = match.Groups["prefix"].Value.Trim();
            if (match.Groups["volume"].Success)
            {
                name.VolumeNumber = Number(match.Groups["volume"].Value);
                name.VolumeKind = VolumeKind.Volume;
            }
            else if (match.Groups["issue"].Success)
            {
                name.VolumeNumber = Number(match.Groups["issue"].Value);
                name.VolumeKind = VolumeKind.Issue;
            }
            if (match.Groups["chapter"].Success)
            {
                name.ChapterNumber = Number(match.Groups["chapter"].Value);
            }
            Group edition = match.Groups["edition"];
            if (edition.Success)
            {
                name.Edition = EditionName(edition.Value.Trim());
                name.TitleHint = stem.Substring(0, edition.Index - EditionSeparator.Length);
            }
        }

        if (name.VolumeNumber == null && folderVolume != null)
        {
            name.VolumeNumber = folderVolume;
            name.VolumeKind = VolumeKind.Volume;
        }
        if (name.IsSpecial && info != null)
        {
            name.VolumeNumber = ComicInfoNumber(info.Volume);
            name.VolumeKind = name.VolumeNumber == null ? null : VolumeKind.Volume;
            name.ChapterNumber = ComicInfoNumber(info.Number);
        }

        if (loose)
        {
            string series = info?.Series?.Trim();
            if (string.IsNullOrEmpty(series))
            {
                series = prefix.Length > 0 ? prefix : stem;
            }
            name.Series = series;
        }
    }

    // A volume folder's name is a volume marker and number, optionally after other text
    // ("One Piece v01"); the number is the folder's volume.
    private static bool VolumeFolder(string folder, out double volume)
    {
        volume = 0;
        Match match = VolumeFolderPattern().Match(folder);
        if (match.Success)
        {
            volume = Number(match.Groups["volume"].Value);
        }
        return match.Success;
    }

    private static string EditionName(string name)
    {
        return string.Equals(name, FileClassifier.StandardEdition, StringComparison.OrdinalIgnoreCase)
            ? FileClassifier.StandardEdition
            : name;
    }

    // ComicInfo's Volume and Number are text; only plain numbers count ("12", "10.5").
    private static double? ComicInfoNumber(string value)
    {
        double? number = null;
        if (value != null && PlainNumberPattern().IsMatch(value.Trim()))
        {
            number = Number(value.Trim());
        }
        return number;
    }

    private static double Number(string digits)
    {
        return double.Parse(digits, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
    }

    // [0-9] rather than \d: \d also matches other scripts' digits, which double.Parse rejects.
    private const string NumberText = @"[0-9]+(?:\.[0-9]+)?";
    private const string VolumeMarker = @"(?:v|vol\.? ?|volume ?)(?<volume>" + NumberText + ")";
    private const string ChapterMarker = @"(?:c|ch\.? ?|chapter ?)(?<chapter>" + NumberText + ")";
    private const string IssueMarker = @"\#(?<issue>" + NumberText + ")";

    [GeneratedRegex(
        @"^(?:(?<prefix>.*?) )?(?:" + VolumeMarker + "(?: " + ChapterMarker + ")?|" + ChapterMarker + "|" + IssueMarker + @")(?: - (?<edition>\S.*))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FileNamePattern();

    [GeneratedRegex(@"^(?:.*? )?" + VolumeMarker + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VolumeFolderPattern();

    [GeneratedRegex("^" + NumberText + "$", RegexOptions.CultureInvariant)]
    private static partial Regex PlainNumberPattern();
}

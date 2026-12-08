using System;
using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Scanning.Models;

namespace Armaria.Server.Scanning;

// Which files a library looks at, decided by extension (Jellyfin-style): EPUB, AZW3, MOBI and
// PDF in a Books library, CBZ and PDF in a Comics library. Files and folders starting with "."
// are hidden (.caltrash, .recycle, .DS_Store) and skipped with everything inside them. Anything
// not listed here is ignored silently (cover.jpg, .opf, .nfo, .txt...).
public static class FileClassifier
{
    public const string StandardEdition = "Standard";

    private static readonly Dictionary<string, string> Unsupported = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".cbz"] = "Comic archives belong in a Comics library.",
        [".cbr"] = "CBR comics aren't supported; convert them to CBZ for a Comics library.",
        [".cb7"] = "CB7 comics aren't supported; convert them to CBZ for a Comics library.",
        [".azw"] = "Old Kindle AZW files aren't supported.",
        [".kfx"] = "Kindle KFX files aren't supported.",
        [".djvu"] = "DjVu files aren't supported.",
        [".fb2"] = "FictionBook (FB2) files aren't supported.",
        [".lit"] = "Microsoft Reader (LIT) files aren't supported.",
    };

    private static readonly Dictionary<string, string> UnsupportedInComics = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".epub"] = "EPUB books belong in a Books library.",
        [".azw3"] = "AZW3 books belong in a Books library.",
        [".mobi"] = "MOBI books belong in a Books library.",
        [".cbr"] = "CBR comics aren't supported; convert them to CBZ.",
        [".cb7"] = "CB7 comics aren't supported; convert them to CBZ.",
    };

    public static bool IsHidden(string name)
    {
        return name.StartsWith('.');
    }

    // Null when the file is ignored.
    public static FoundFileKind? Classify(string name, out string problem)
    {
        return Classify(name, LibraryType.Books, out problem);
    }

    public static FoundFileKind? Classify(string name, LibraryType type, out string problem)
    {
        problem = null;
        FoundFileKind? kind = null;
        string extension = Extension(name);
        Dictionary<string, string> unsupported = type == LibraryType.Comics ? UnsupportedInComics : Unsupported;
        if (IsHidden(name))
        {
            kind = null;
        }
        else if (FormatRank(extension, type) >= 0)
        {
            kind = FoundFileKind.Book;
        }
        else if (unsupported.TryGetValue(extension, out string reason))
        {
            kind = FoundFileKind.Unsupported;
            problem = reason;
        }
        return kind;
    }

    // Comics libraries: CBZ > PDF; -1 for anything else.
    public static int FormatRank(string extension, LibraryType type)
    {
        int rank = type == LibraryType.Books
            ? FormatRank(extension)
            : extension.ToLowerInvariant() switch
            {
                ".cbz" => 0,
                ".pdf" => 1,
                _ => -1,
            };
        return rank;
    }

    // Whether a file of this format (read from its content) belongs in this type of library;
    // null when it does, else why not.
    public static string FormatMismatch(FileFormat format, LibraryType type)
    {
        string problem = null;
        if (type == LibraryType.Books && format == FileFormat.Cbz)
        {
            problem = Unsupported[".cbz"];
        }
        else if (type == LibraryType.Comics && format != FileFormat.Cbz && format != FileFormat.Pdf)
        {
            problem = UnsupportedInComics["." + format.ToString().ToLowerInvariant()];
        }
        return problem;
    }

    // The default-file order, EPUB > AZW3 > MOBI > PDF; -1 for anything else.
    public static int FormatRank(string extension)
    {
        int rank = extension.ToLowerInvariant() switch
        {
            ".epub" => 0,
            ".azw3" => 1,
            ".mobi" => 2,
            ".pdf" => 3,
            _ => -1,
        };
        return rank;
    }

    // ".epub", or "" when there's none.
    public static string Extension(string name)
    {
        int dot = name.LastIndexOf('.');
        return dot <= 0 ? "" : name.Substring(dot);
    }

    public static string WithoutExtension(string name)
    {
        int dot = name.LastIndexOf('.');
        return dot <= 0 ? name : name.Substring(0, dot);
    }
}

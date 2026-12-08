using System;
using System.Collections.Generic;
using System.Globalization;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats.Models;
using Armaria.Server.Scanning.Models;

namespace Armaria.Server.Scanning;

// Groups a Comics library's files into books by the Comics naming convention (ComicNaming):
// - One book per series, series edition and number: Berserk v01.cbz, Berserk v01 - Color.cbz
//   and Berserk v01.pdf are one book, the first two its Standard and Color editions, the PDF
//   another format of the Standard edition.
// - A Special (no number) is a book of its own per name: Berserk - Prototype.cbz and
//   Berserk - Prototype.pdf are one book.
// - Series names match ignoring case, so loose files whose series name comes out the same share
//   a series, with each other and with a series folder of that name.
// ComicInfo is only asked for where the path can't say everything: a loose file's series, and
// the numbers of a file whose path has none.
public static class ComicGrouper
{
    public static List<FoundBook> Group(IEnumerable<FoundFile> files, Func<FoundFile, ComicInfoNames> comicInfo)
    {
        Dictionary<string, FoundBook> books = new Dictionary<string, FoundBook>(StringComparer.Ordinal);
        List<FoundBook> ordered = new List<FoundBook>();
        foreach (FoundFile file in files)
        {
            if (file.Kind == FoundFileKind.Book)
            {
                ComicName name = ComicNaming.Parse(file.RelativePath, null);
                bool loose = file.Folder.Length == 0;
                if (name.Problem == null && (loose || name.IsSpecial))
                {
                    ComicInfoNames info = comicInfo(file);
                    if (info != null)
                    {
                        name = ComicNaming.Parse(file.RelativePath, info);
                    }
                }
                if (name.Problem == null)
                {
                    string key = Key(name);
                    if (!books.TryGetValue(key, out FoundBook book))
                    {
                        book = new FoundBook { Key = key, TitleHint = name.TitleHint, Comic = name };
                        books[key] = book;
                        ordered.Add(book);
                    }
                    AddToEdition(book, name.Edition, file);
                }
            }
        }

        foreach (FoundBook book in ordered)
        {
            book.Editions.Sort(CompareEditions);
            foreach (FoundEdition edition in book.Editions)
            {
                edition.Files.Sort(CompareFiles);
            }
        }
        ordered.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
        return ordered;
    }

    // "berserk|standard|v1|c" or "berserk|standard|special|berserk - prototype": what makes two
    // files the same book. Numbers in invariant form, so 1 and 01 match.
    private static string Key(ComicName name)
    {
        string where = name.Series.ToLowerInvariant() + "|" + name.SeriesEdition.ToLowerInvariant() + "|";
        string which = name.IsSpecial
            ? "special|" + name.TitleHint.ToLowerInvariant()
            : "v" + Number(name.VolumeNumber) + "|c" + Number(name.ChapterNumber);
        return where + which;
    }

    private static string Number(double? number)
    {
        return number?.ToString("R", CultureInfo.InvariantCulture) ?? "";
    }

    private static void AddToEdition(FoundBook book, string name, FoundFile file)
    {
        FoundEdition edition = book.Editions.Find(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
        if (edition == null)
        {
            edition = new FoundEdition { Name = name };
            book.Editions.Add(edition);
        }
        edition.Files.Add(file);
    }

    private static int CompareEditions(FoundEdition a, FoundEdition b)
    {
        bool aStandard = string.Equals(a.Name, FileClassifier.StandardEdition, StringComparison.OrdinalIgnoreCase);
        bool bStandard = string.Equals(b.Name, FileClassifier.StandardEdition, StringComparison.OrdinalIgnoreCase);
        int result = aStandard == bStandard
            ? string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase)
            : (aStandard ? -1 : 1);
        return result;
    }

    // CBZ before PDF, then by path.
    private static int CompareFiles(FoundFile a, FoundFile b)
    {
        int result = FileClassifier.FormatRank(FileClassifier.Extension(a.Name), LibraryType.Comics)
            .CompareTo(FileClassifier.FormatRank(FileClassifier.Extension(b.Name), LibraryType.Comics));
        if (result == 0)
        {
            result = string.CompareOrdinal(a.RelativePath, b.RelativePath);
        }
        return result;
    }
}

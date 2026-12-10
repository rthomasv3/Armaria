using System;
using System.Collections.Generic;
using Armaria.Server.Scanning.Models;

namespace Armaria.Server.Scanning;

// The documented naming convention for Books libraries, applied strictly (Jellyfin-style),
// with no special cases for other tools' layouts:
// - In a folder, a file named exactly like the folder is that book's Standard edition:
//   Dune/Dune.epub.
// - A file named "<folder> - <suffix>" is the edition <suffix>:
//   Dune/Dune - Collector's Edition.epub. Name matching ignores case.
// - Same name, different extensions: formats of one edition (Dune.epub + Dune.mobi).
// - Any other file is a book of its own (Misc/Neuromancer.epub, or Dune/Dune Messiah.epub),
//   as is every file directly in the library root. Parent folders never matter, so
//   Author/Title/ and plain Title/ both work.
public static class BookGrouper
{
    private const string EditionSeparator = " - ";

    public static List<FoundBook> Group(IEnumerable<FoundFile> files)
    {
        Dictionary<string, FoundBook> books = new Dictionary<string, FoundBook>(StringComparer.Ordinal);
        List<FoundBook> ordered = new List<FoundBook>();
        foreach (FoundFile file in files)
        {
            if (file.Kind == FoundFileKind.Book)
            {
                string key;
                string titleHint;
                string edition;
                if (MatchFolder(file, out edition))
                {
                    key = file.Folder;
                    titleHint = FolderName(file.Folder);
                }
                else
                {
                    key = file.RelativePath;
                    titleHint = FileClassifier.WithoutExtension(file.Name);
                    edition = FileClassifier.StandardEdition;
                }

                if (!books.TryGetValue(key, out FoundBook book))
                {
                    book = new FoundBook { Key = key, TitleHint = titleHint };
                    books[key] = book;
                    ordered.Add(book);
                }
                AddToEdition(book, edition, file);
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

    // True when the file belongs to its folder's book, with the edition it names.
    private static bool MatchFolder(FoundFile file, out string edition)
    {
        return MatchFolder(file.Folder, file.Name, out edition);
    }

    // The same for a folder ("Frank Herbert/Dune", "" for the library root) and a file name
    // in it ("Dune - Illustrated.epub").
    public static bool MatchFolder(string folder, string fileName, out string edition)
    {
        edition = null;
        bool matched = false;
        if (folder.Length > 0)
        {
            string folderName = FolderName(folder);
            string name = FileClassifier.WithoutExtension(fileName);
            if (string.Equals(name, folderName, StringComparison.OrdinalIgnoreCase))
            {
                edition = FileClassifier.StandardEdition;
                matched = true;
            }
            else if (name.StartsWith(folderName + EditionSeparator, StringComparison.OrdinalIgnoreCase))
            {
                string suffix = name.Substring(folderName.Length + EditionSeparator.Length).Trim();
                if (suffix.Length > 0)
                {
                    edition = suffix;
                    matched = true;
                }
            }
        }
        return matched;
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

    public static string FolderName(string folder)
    {
        return folder.Substring(folder.LastIndexOf('/') + 1);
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

    private static int CompareFiles(FoundFile a, FoundFile b)
    {
        int result = FileClassifier.FormatRank(FileClassifier.Extension(a.Name))
            .CompareTo(FileClassifier.FormatRank(FileClassifier.Extension(b.Name)));
        if (result == 0)
        {
            result = string.CompareOrdinal(a.RelativePath, b.RelativePath);
        }
        return result;
    }
}

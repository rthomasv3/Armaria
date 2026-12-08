using System;
using System.Collections.Generic;
using System.IO;

namespace Armaria.Server.Services;

// Import rules for titles and names: sort titles, display and sort names for authors, and a
// title from the file name when a file has none.
public static class MetadataRules
{
    private static readonly string[] LeadingArticles = { "The ", "A ", "An " };
    private static readonly HashSet<string> NameSuffixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Jr.", "Jr", "Sr.", "Sr", "II", "III", "IV",
    };
    // "Random House, Inc." is a company, not "Inc. Random House".
    private static readonly HashSet<string> CompanyEndings = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Inc.", "Inc", "Ltd.", "Ltd", "LLC", "Co.", "Corp.",
    };

    // The file's sort title when it gives one; otherwise a leading English article moves to
    // the end ("The Way of Kings" -> "Way of Kings, The").
    public static string SortTitle(string title, string fromFile)
    {
        string sort = string.IsNullOrWhiteSpace(fromFile) ? null : fromFile.Trim();
        if (sort == null)
        {
            sort = title;
            foreach (string article in LeadingArticles)
            {
                if (title.Length > article.Length && title.StartsWith(article, StringComparison.OrdinalIgnoreCase))
                {
                    sort = $"{title.Substring(article.Length)}, {title.Substring(0, article.Length - 1)}";
                    break;
                }
            }
        }
        return sort;
    }

    // "Leiber, Fritz" as a display name (common in MOBI) becomes "Fritz Leiber"; any other
    // name is returned unchanged.
    public static string DisplayName(string name)
    {
        string display = name;
        int comma = name.IndexOf(',');
        if (comma > 0 && comma == name.LastIndexOf(',') && comma < name.Length - 1)
        {
            string last = name.Substring(0, comma).Trim();
            string first = name.Substring(comma + 1).Trim();
            if (last.Length > 0 && first.Length > 0 && !NameSuffixes.Contains(first) && !CompanyEndings.Contains(first))
            {
                display = $"{first} {last}";
            }
        }
        return display;
    }

    // The file's sort name, unless it's just the multi-word name again (Calibre sometimes
    // writes file-as="Robin Hobb"); otherwise the last word first, keeping suffixes with the
    // given names: "Henry Ford II" -> "Ford, Henry II". One-word names and names
    // without spaces (e.g. Japanese) stay as they are.
    public static string AuthorSortName(string displayName, string originalName, string fromFile)
    {
        string sort = null;
        string given = string.IsNullOrWhiteSpace(fromFile) ? null : fromFile.Trim();
        if (given != null && !(given == displayName && displayName.Contains(' ')))
        {
            sort = given;
        }
        else if (originalName != displayName)
        {
            // The file wrote "Leiber, Fritz": that already is the sort form.
            sort = originalName;
        }
        else
        {
            List<string> words = new List<string>(displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            string suffix = null;
            if (words.Count > 2 && NameSuffixes.Contains(words[^1]))
            {
                suffix = words[^1];
                words.RemoveAt(words.Count - 1);
            }
            if (words.Count < 2)
            {
                sort = displayName;
            }
            else
            {
                string last = words[^1];
                words.RemoveAt(words.Count - 1);
                sort = $"{last}, {string.Join(' ', words)}" + (suffix == null ? "" : $" {suffix}");
            }
        }
        return sort;
    }

    // The filename without its extension, underscores as spaces: the title when a file has none.
    public static string TitleFromFileName(string relativePath)
    {
        string name = Path.GetFileNameWithoutExtension(relativePath).Replace('_', ' ').Trim();
        return string.IsNullOrEmpty(name) ? "Untitled" : name;
    }
}

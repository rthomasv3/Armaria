using System;
using System.Collections.Generic;

namespace Armaria.Server.Services;

// The built-in genres and their aliases. A subject that matches one of these, or a genre
// already in the database, is a genre; anything else is a tag.
// Matching ignores case. Only canonical names are stored.
public static class GenreList
{
    private static readonly Dictionary<string, string> Canonical = Build(new Dictionary<string, string[]>
    {
        ["Fantasy"] = new string[0],
        ["Science Fiction"] = new[] { "Sci-Fi", "SF", "Science-Fiction", "SciFi" },
        ["Horror"] = new string[0],
        ["Mystery"] = new[] { "Mysteries", "Detective" },
        ["Thriller"] = new[] { "Thrillers", "Suspense" },
        ["Crime"] = new string[0],
        ["Romance"] = new string[0],
        ["Historical Fiction"] = new string[0],
        ["Literary Fiction"] = new[] { "Literary" },
        ["Young Adult"] = new[] { "YA", "Teen" },
        ["Children's"] = new[] { "Children", "Juvenile", "Kids" },
        ["Classics"] = new[] { "Classic" },
        ["Adventure"] = new[] { "Action & Adventure", "Action and Adventure" },
        ["Humor"] = new[] { "Humour", "Comedy" },
        ["Poetry"] = new string[0],
        ["Drama"] = new[] { "Plays" },
        ["Short Stories"] = new string[0],
        ["Manga"] = new string[0],
        ["Biography"] = new[] { "Biography & Autobiography", "Memoir", "Autobiography" },
        ["Nonfiction"] = new[] { "Non-fiction", "Non Fiction" },
        ["History"] = new string[0],
        ["Science"] = new string[0],
        ["Philosophy"] = new string[0],
        ["Religion"] = new string[0],
        ["Self-Help"] = new string[0],
        ["Business"] = new string[0],
        ["Cooking"] = new string[0],
        ["Travel"] = new string[0],
        ["Art"] = new string[0],
    });

    // A genre a metadata source named: its canonical form when it's on the list or already
    // stored, otherwise the source's name, in title case when it was all lowercase
    // ("comedy drama" -> "Comedy Drama").
    public static string FromSource(string name, IEnumerable<string> existingGenres)
    {
        string genre = Match(name, existingGenres);
        if (genre == null)
        {
            genre = name.Trim();
            if (genre == genre.ToLowerInvariant())
            {
                char[] chars = genre.ToCharArray();
                for (int i = 0; i < chars.Length; i++)
                {
                    if (i == 0 || chars[i - 1] == ' ' || chars[i - 1] == '-')
                    {
                        chars[i] = char.ToUpperInvariant(chars[i]);
                    }
                }
                genre = new string(chars);
            }
        }
        return genre;
    }

    // The canonical genre for a subject, or null when it's a tag.
    public static string Match(string subject, IEnumerable<string> existingGenres)
    {
        string genre = Canonical.GetValueOrDefault(subject.Trim());
        if (genre == null)
        {
            foreach (string existing in existingGenres)
            {
                if (string.Equals(existing, subject.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    genre = existing;
                    break;
                }
            }
        }
        return genre;
    }

    private static Dictionary<string, string> Build(Dictionary<string, string[]> genres)
    {
        Dictionary<string, string> lookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string[]> genre in genres)
        {
            lookup[genre.Key] = genre.Key;
            foreach (string alias in genre.Value)
            {
                lookup[alias] = genre.Key;
            }
        }
        return lookup;
    }
}

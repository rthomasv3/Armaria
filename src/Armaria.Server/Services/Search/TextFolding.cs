using System.Collections.Generic;
using System.Text;

namespace Armaria.Server.Services.Search;

// Folds text for library search, so "pokemon" finds "Pokémon", "ＯＮＥ" finds "One",
// "lodz" finds "Łódź" and a straight apostrophe finds a curly one: lowercase, accents
// dropped, compatibility forms to normal ones, a few letters spelled out (æ -> ae).
// It's our own table, not .NET's Normalize, which does nothing in invariant mode. The table
// is FoldingTable.g.cs, written by tools/FoldingTableGenerator, which lists the rules.
public static partial class TextFolding
{
    // Per block of 256 characters: null when nothing in it folds, else what each one
    // folds to (null = itself).
    private static readonly string[][] Blocks = Build();

    public static string Fold(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        // Plain lowercase ASCII (most text) comes back as it is.
        int i = 0;
        while (i < text.Length && text[i] < 0x80 && (text[i] < 'A' || text[i] > 'Z'))
        {
            i++;
        }
        if (i == text.Length)
        {
            return text;
        }

        StringBuilder folded = new StringBuilder(text.Length + 8);
        folded.Append(text, 0, i);
        for (; i < text.Length; i++)
        {
            char c = text[i];
            if (c < 0x80)
            {
                folded.Append(c >= 'A' && c <= 'Z' ? (char)(c + ('a' - 'A')) : c);
            }
            else
            {
                string to = Blocks[c >> 8]?[c & 0xFF];
                if (to != null)
                {
                    folded.Append(to);
                }
                else
                {
                    folded.Append(c);
                }
            }
        }
        return folded.ToString();
    }

    // What one character outside ASCII folds to, or null when it stays as it is.
    public static string Lookup(char c)
    {
        return Blocks[c >> 8]?[c & 0xFF];
    }

    private static string[][] Build()
    {
        string[][] blocks = new string[256][];
        Dictionary<string, string> shared = new Dictionary<string, string>();
        foreach (string line in TableLines())
        {
            int at = 0;
            while (at < line.Length)
            {
                char c = line[at];
                int length = line[at + 1];
                string to = line.Substring(at + 2, length);
                if (!shared.TryGetValue(to, out string same))
                {
                    shared[to] = same = to;
                }
                (blocks[c >> 8] ??= new string[256])[c & 0xFF] = same;
                at += 2 + length;
            }
        }
        return blocks;
    }
}

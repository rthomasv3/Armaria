using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Armaria.Server.Services.Search;

// The text library search compares: folded (TextFolding), with every run of anything
// that isn't a letter or digit made one space, trimmed. "Dune: Messiah" and "dune messiah"
// are the same, and so are "Philosopher’s" and "philosopher s". The query and every name
// go through the same thing, so a phrase matches wherever it appears as typed.
public static class SearchText
{
    public static string Of(string text)
    {
        return Build(text, null);
    }

    // Where a phrase (already SearchText) first appears in the original text, as a start
    // and length in the original's characters, for highlighting; null when it doesn't.
    public static (int Start, int Length)? Find(string text, string phrase)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(phrase))
        {
            return null;
        }
        List<int> origin = new List<int>(text.Length);
        string searchable = Build(text, origin);
        int at = searchable.IndexOf(phrase, System.StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }
        int start = origin[at];
        int end = origin[at + phrase.Length - 1] + 1;
        // A folded character can come from a surrogate pair; end on the whole of it.
        if (end < text.Length && char.IsLowSurrogate(text[end]))
        {
            end++;
        }
        return (start, end - start);
    }

    // origin, when given, gets the original index of each character of the result.
    private static string Build(string text, List<int> origin)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }
        if (origin == null && IsPlain(text))
        {
            return text;
        }

        StringBuilder result = new StringBuilder(text.Length);
        bool pendingSpace = false;
        int pendingAt = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c < 0x80)
            {
                Add(c >= 'A' && c <= 'Z' ? (char)(c + ('a' - 'A')) : c, i);
            }
            else if (TextFolding.Lookup(c) is string folded)
            {
                foreach (char f in folded)
                {
                    Add(f, i);
                }
            }
            else
            {
                Add(c, i);
            }
        }
        return result.ToString();

        void Add(char c, int at)
        {
            if (Keeps(c))
            {
                if (pendingSpace && result.Length > 0)
                {
                    result.Append(' ');
                    origin?.Add(pendingAt);
                }
                pendingSpace = false;
                result.Append(c);
                origin?.Add(at);
            }
            else if (!pendingSpace)
            {
                pendingSpace = true;
                pendingAt = at;
            }
        }
    }

    private static bool Keeps(char c)
    {
        if (c < 0x80)
        {
            return (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9');
        }
        UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(c);
        return char.IsLetterOrDigit(c) || category == UnicodeCategory.NonSpacingMark || category == UnicodeCategory.SpacingCombiningMark
            || char.IsSurrogate(c);
    }

    // Already lowercase ASCII letters and digits with single spaces between words: the
    // text is its own search text.
    private static bool IsPlain(string text)
    {
        if (text[0] == ' ' || text[^1] == ' ')
        {
            return false;
        }
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == ' ')
            {
                if (text[i - 1] == ' ')
                {
                    return false;
                }
            }
            else if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')))
            {
                return false;
            }
        }
        return true;
    }
}

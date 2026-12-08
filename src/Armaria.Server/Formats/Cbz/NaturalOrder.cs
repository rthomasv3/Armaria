using System;
using System.Collections.Generic;

namespace Armaria.Server.Formats.Cbz;

// Natural order for page paths: runs of digits compare as numbers, the rest ignoring case,
// so p2 < p10 and p000 < p000x1 < p000x2 < p001. Names equal that way (p01 vs p1, P1 vs p1)
// fall back to ordinal order, so the order is always the same.
public sealed class NaturalOrder : IComparer<string>
{
    public static readonly NaturalOrder Instance = new NaturalOrder();

    public int Compare(string a, string b)
    {
        int result = 0;
        int i = 0;
        int j = 0;
        while (result == 0 && i < a.Length && j < b.Length)
        {
            if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
            {
                int aEnd = DigitsEnd(a, i);
                int bEnd = DigitsEnd(b, j);
                result = CompareNumbers(a.AsSpan(i, aEnd - i), b.AsSpan(j, bEnd - j));
                i = aEnd;
                j = bEnd;
            }
            else
            {
                result = char.ToLowerInvariant(a[i]).CompareTo(char.ToLowerInvariant(b[j]));
                i++;
                j++;
            }
        }
        if (result == 0)
        {
            // One ran out first: the shorter (a prefix of the other) comes first.
            result = (a.Length - i).CompareTo(b.Length - j);
        }
        if (result == 0)
        {
            result = string.CompareOrdinal(a, b);
        }
        return result;
    }

    private static int DigitsEnd(string text, int start)
    {
        int end = start;
        while (end < text.Length && char.IsAsciiDigit(text[end]))
        {
            end++;
        }
        return end;
    }

    // Leading zeros don't count; then the longer number is bigger, else digit by digit.
    private static int CompareNumbers(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        ReadOnlySpan<char> aDigits = a.TrimStart('0');
        ReadOnlySpan<char> bDigits = b.TrimStart('0');
        int result = aDigits.Length.CompareTo(bDigits.Length);
        if (result == 0)
        {
            result = aDigits.SequenceCompareTo(bDigits);
        }
        return result;
    }
}

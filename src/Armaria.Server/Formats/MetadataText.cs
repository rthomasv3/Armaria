using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Armaria.Server.Formats;

// Small text clean-ups shared by the format readers.
public static partial class MetadataText
{
    // Trimmed, inner whitespace collapsed; null when nothing is left.
    public static string Clean(string text)
    {
        string cleaned = null;
        if (text != null)
        {
            cleaned = WhitespaceRun().Replace(text, " ").Trim();
            if (cleaned.Length == 0)
            {
                cleaned = null;
            }
        }
        return cleaned;
    }

    // Book descriptions arrive as HTML (Calibre, publishers). Stored as plain text:
    // block elements become paragraphs separated by a blank line, everything else is
    // stripped, entities decoded. Plain text in, plain text out.
    public static string HtmlToText(string html)
    {
        string text = null;
        if (!string.IsNullOrWhiteSpace(html))
        {
            string marked = BlockTag().Replace(html, "\n\n");
            marked = LineBreakTag().Replace(marked, "\n");
            string stripped = WebUtility.HtmlDecode(AnyTag().Replace(marked, ""));
            List<string> paragraphs = new List<string>();
            foreach (string block in BlankLines().Split(stripped))
            {
                string paragraph = Clean(block);
                if (paragraph != null)
                {
                    paragraphs.Add(paragraph);
                }
            }
            text = paragraphs.Count == 0 ? null : string.Join("\n\n", paragraphs);
        }
        return text;
    }

    // The year from a date like "1966-01-02T00:00:00+00:00" or "2010"; null when absent.
    // Calibre writes 0101-01-01 for "no date", which is treated as none.
    public static int? ParseYear(string date)
    {
        int? year = null;
        string trimmed = date?.Trim();
        if (trimmed != null && trimmed.Length >= 4
            && int.TryParse(trimmed.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out int parsed)
            && parsed > 1000)
        {
            year = parsed;
        }
        return year;
    }

    // A series position like "3.0" or "2.5"; null when absent or unparseable.
    public static double? ParsePosition(string position)
    {
        double? parsed = null;
        if (double.TryParse(position?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            && double.IsFinite(value) && value >= 0)
        {
            parsed = value;
        }
        return parsed;
    }

    // The ISBN's digits (with a trailing X for ISBN-10) when the checksum is valid; null
    // otherwise. Accepts "urn:isbn:", "ISBN ", hyphens and spaces.
    public static string NormalizeIsbn(string candidate)
    {
        string isbn = null;
        if (candidate != null)
        {
            StringBuilder digits = new StringBuilder(13);
            string value = candidate.Trim();
            if (value.StartsWith("urn:isbn:", StringComparison.OrdinalIgnoreCase))
            {
                value = value.Substring(9);
            }
            else if (value.StartsWith("isbn", StringComparison.OrdinalIgnoreCase))
            {
                value = value.Substring(4).TrimStart(':', ' ');
            }

            bool valid = true;
            foreach (char c in value)
            {
                if (char.IsAsciiDigit(c) || ((c == 'X' || c == 'x') && digits.Length == 9))
                {
                    digits.Append(char.ToUpperInvariant(c));
                }
                else if (c != '-' && c != ' ')
                {
                    valid = false;
                    break;
                }
            }

            string result = digits.ToString();
            if (valid && !IsPlaceholder(result)
                && ((result.Length == 13 && IsValidIsbn13(result)) || (result.Length == 10 && IsValidIsbn10(result))))
            {
                isbn = result;
            }
        }
        return isbn;
    }

    // "0000000000" (and its ISBN-13 form 9780000000002) passes the checksum, and junk
    // records on Open Library carry it. Nine identical digits between the prefix and the
    // check digit are never a real ISBN.
    private static bool IsPlaceholder(string digits)
    {
        int start = digits.Length == 13 ? 3 : 0;
        bool placeholder = digits.Length == 10 || digits.Length == 13;
        for (int i = start + 1; i < start + 9 && placeholder; i++)
        {
            placeholder = digits[i] == digits[start];
        }
        return placeholder;
    }

    private static bool IsValidIsbn13(string digits)
    {
        int sum = 0;
        for (int i = 0; i < 13; i++)
        {
            int d = digits[i] - '0';
            if (d < 0 || d > 9)
            {
                return false;
            }
            sum += i % 2 == 0 ? d : d * 3;
        }
        return sum % 10 == 0 && (digits.StartsWith("978", StringComparison.Ordinal) || digits.StartsWith("979", StringComparison.Ordinal));
    }

    private static bool IsValidIsbn10(string digits)
    {
        int sum = 0;
        for (int i = 0; i < 10; i++)
        {
            int d = digits[i] == 'X' ? 10 : digits[i] - '0';
            sum += d * (10 - i);
        }
        return sum % 11 == 0;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRun();

    [GeneratedRegex(@"</?(p|div|h[1-6]|li|ul|ol|blockquote|section|article|tr|table)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockTag();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreakTag();

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex AnyTag();

    [GeneratedRegex(@"\n\s*\n")]
    private static partial Regex BlankLines();
}

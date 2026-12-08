using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Armaria.Server.Positions;

// A KOReader (crengine) position in an EPUB, as its sync sends it:
//   /body/DocFragment[11]/body/div/p[11]/text()[1].96    a character
//   /body/DocFragment[19]/body/div/p[30].0               an element (its start; ".0" may be
//                                                        left out)
//   /body/DocFragment[20].0                              a chapter's start
// DocFragment[N] is spine item N (from 1). The steps under it start at the chapter's
// <body>; [n] counts same-named element siblings and text()[k] the text pieces crengine
// keeps, both from 1, and either may be left out when it's 1. The offset counts code points
// in crengine's text (whitespace collapsed).
public sealed class XPointer
{
    private const string Prefix = "/body/DocFragment[";

    // From 1.
    public int Fragment { get; init; }
    // Under the chapter's <body> (which isn't listed); empty for the body itself.
    public IReadOnlyList<(string Name, int Index)> Steps { get; init; } = Array.Empty<(string, int)>();
    // The text piece (from 1); null for an element pointer.
    public int? Text { get; init; }
    // Code points into the text piece; null for an element pointer. A chapter start is the
    // body with offset 0.
    public int? Offset { get; init; }
    // "/body/DocFragment[N].0": the chapter as a whole.
    public bool IsChapterStart { get; init; }

    public static XPointer ChapterStart(int fragment)
    {
        return new XPointer { Fragment = fragment, IsChapterStart = true, Offset = 0 };
    }

    // Null for anything that isn't one of the three shapes above.
    public static XPointer Parse(string text)
    {
        if (text == null || !text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }
        int close = text.IndexOf(']', Prefix.Length);
        if (close < 0 || !TryNumber(text.AsSpan(Prefix.Length, close - Prefix.Length), out int fragment) || fragment < 1)
        {
            return null;
        }
        string rest = text.Substring(close + 1);
        if (rest == ".0" || rest.Length == 0)
        {
            return new XPointer { Fragment = fragment, IsChapterStart = true, Offset = 0 };
        }
        if (!rest.StartsWith("/body", StringComparison.Ordinal))
        {
            return null;
        }
        rest = rest.Substring("/body".Length);
        // Old DOM versions write body[1].
        if (rest.StartsWith("[1]", StringComparison.Ordinal))
        {
            rest = rest.Substring(3);
        }

        List<(string, int)> steps = new List<(string, int)>();
        int? textIndex = null;
        int? offset = null;
        int at = 0;
        while (at < rest.Length)
        {
            if (rest[at] != '/')
            {
                return null;
            }
            int end = at + 1;
            while (end < rest.Length && rest[end] != '/')
            {
                end++;
            }
            string step = rest.Substring(at + 1, end - at - 1);
            at = end;
            if (step.StartsWith("text()", StringComparison.Ordinal))
            {
                // The last step: text(), text()[k], each with .offset.
                if (at != rest.Length || !ParseText(step.Substring("text()".Length), out int k, out int o))
                {
                    return null;
                }
                textIndex = k;
                offset = o;
            }
            else
            {
                if (!ParseElement(step, out string name, out int index, out int? elementOffset))
                {
                    return null;
                }
                steps.Add((name, index));
                if (elementOffset != null)
                {
                    // "p[3].0": an element with an offset is its start.
                    if (at != rest.Length || elementOffset.Value != 0)
                    {
                        return null;
                    }
                }
            }
        }
        return new XPointer { Fragment = fragment, Steps = steps, Text = textIndex, Offset = offset };
    }

    // As KOReader writes it: [n] and text()[k] only where there's more than one.
    // `siblings(i)` is how many same-named siblings step i has; `pieces` how many text pieces
    // its last element has.
    public string Format(Func<int, int> siblings, int pieces)
    {
        StringBuilder text = new StringBuilder(Prefix).Append(Fragment.ToString(CultureInfo.InvariantCulture)).Append(']');
        if (IsChapterStart)
        {
            return text.Append(".0").ToString();
        }
        text.Append("/body");
        for (int i = 0; i < Steps.Count; i++)
        {
            text.Append('/').Append(Steps[i].Name);
            if (siblings(i) > 1)
            {
                text.Append('[').Append(Steps[i].Index.ToString(CultureInfo.InvariantCulture)).Append(']');
            }
        }
        if (Text != null)
        {
            text.Append("/text()");
            if (pieces > 1)
            {
                text.Append('[').Append(Text.Value.ToString(CultureInfo.InvariantCulture)).Append(']');
            }
            text.Append('.').Append(Offset.Value.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            // An element's start, as KOReader writes it ("p[3].0", "img.0").
            text.Append(".0");
        }
        return text.ToString();
    }

    // "p", "p[3]", "p[3].0"
    private static bool ParseElement(string step, out string name, out int index, out int? offset)
    {
        name = step;
        index = 1;
        offset = null;
        int dot = step.LastIndexOf('.');
        if (dot > 0 && step.IndexOf(']', dot) < 0)
        {
            if (!TryNumber(step.AsSpan(dot + 1), out int o))
            {
                return false;
            }
            offset = o;
            name = step.Substring(0, dot);
        }
        int open = name.IndexOf('[');
        if (open >= 0)
        {
            if (!name.EndsWith(']') || !TryNumber(name.AsSpan(open + 1, name.Length - open - 2), out index) || index < 1)
            {
                return false;
            }
            name = name.Substring(0, open);
        }
        return name.Length > 0 && name.IndexOfAny(new[] { '[', ']', '(', ')', '.' }) < 0;
    }

    // "", "[2]" then ".96"
    private static bool ParseText(string rest, out int index, out int offset)
    {
        index = 1;
        offset = 0;
        if (rest.StartsWith('['))
        {
            int close = rest.IndexOf(']');
            if (close < 0 || !TryNumber(rest.AsSpan(1, close - 1), out index) || index < 1)
            {
                return false;
            }
            rest = rest.Substring(close + 1);
        }
        return rest.StartsWith('.') && TryNumber(rest.AsSpan(1), out offset);
    }

    private static bool TryNumber(ReadOnlySpan<char> text, out int value)
    {
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace Armaria.Server.Positions;

// How crengine (KOReader's engine) sees a chapter's XHTML, worked out from KOReader
// v2026.07.1's own pointers for a test book (its engine run headlessly):
// - Elements are counted by name among their siblings, all of them.
// - Text pieces are an element's own text and CDATA nodes; a comment splits them.
//   Outside <pre> a piece that's only whitespace is dropped when it's first among the
//   element's children, or next to a block element; between two inline elements it stays.
// - Offsets count code points, with each run of spaces, tabs and line breaks collapsed to
//   one space (a non-breaking space is a character of its own). In <pre> nothing collapses,
//   but a newline right after <pre> is dropped.
public static class CrengineText
{
    // Block-level by crengine's epub.css; anything else is inline.
    private static readonly HashSet<string> Blocks = new HashSet<string>(StringComparer.Ordinal)
    {
        "address", "article", "aside", "blockquote", "body", "caption", "center", "col", "colgroup", "dd", "details",
        "dialog", "dir", "div", "dl", "dt", "fieldset", "figcaption", "figure", "footer", "form", "frameset", "h1", "h2",
        "h3", "h4", "h5", "h6", "header", "hgroup", "hr", "html", "legend", "li", "listing", "main", "menu", "nav", "ol",
        "optgroup", "option", "p", "plaintext", "pre", "section", "summary", "table", "tbody", "td", "tfoot", "th",
        "thead", "tr", "ul", "xmp",
    };

    public static string Name(XElement element)
    {
        return element.Name.LocalName.ToLowerInvariant();
    }

    public static bool IsBlock(XElement element)
    {
        return Blocks.Contains(Name(element));
    }

    public static bool InPre(XElement element)
    {
        for (XElement e = element; e != null; e = e.Parent)
        {
            if (Name(e) == "pre")
            {
                return true;
            }
        }
        return false;
    }

    // The element's text pieces as crengine counts them, in order.
    public static List<XText> Pieces(XElement element)
    {
        List<XNode> children = element.Nodes().Where(n => n is XElement || n is XText).ToList();
        List<XText> pieces = new List<XText>();
        bool pre = InPre(element);
        for (int i = 0; i < children.Count; i++)
        {
            if (children[i] is XText text)
            {
                bool blank = !pre && IsBlank(text.Value);
                bool dropped = blank && (i == 0 || IsBlockElement(children[i - 1])
                    || (i + 1 < children.Count && IsBlockElement(children[i + 1])));
                if (!dropped)
                {
                    pieces.Add(text);
                }
            }
        }
        return pieces;
    }

    // Same-named element siblings (1 for an only child of its name) and this one's place
    // among them, from 1.
    public static (int Index, int Count) PlaceAmongNamesakes(XElement element)
    {
        string name = Name(element);
        int index = 1;
        int count = 0;
        foreach (XElement sibling in element.Parent?.Elements() ?? new[] { element })
        {
            if (Name(sibling) == name)
            {
                count++;
                if (sibling == element)
                {
                    index = count;
                }
            }
        }
        return (index, count);
    }

    // The n-th child element named `name` (from 1), or null.
    public static XElement Child(XElement parent, string name, int index)
    {
        int count = 0;
        foreach (XElement child in parent.Elements())
        {
            if (Name(child) == name && ++count == index)
            {
                return child;
            }
        }
        return null;
    }

    // crengine's length of a piece: code points after collapsing.
    public static int Length(XText piece)
    {
        return ToCrengine(piece, piece.Value.Length);
    }

    // The UTF-16 index in the piece's raw text where crengine's offset lands; null past
    // the end. An offset at the end is the raw end.
    public static int? ToRaw(XText piece, int offset)
    {
        string raw = piece.Value;
        bool pre = piece.Parent != null && InPre(piece.Parent);
        int i = Skipped(piece, pre);
        int count = 0;
        while (i < raw.Length)
        {
            if (count == offset)
            {
                return i;
            }
            if (!pre && IsSpace(raw[i]))
            {
                while (i < raw.Length && IsSpace(raw[i]))
                {
                    i++;
                }
            }
            else
            {
                i += char.IsHighSurrogate(raw[i]) && i + 1 < raw.Length && char.IsLowSurrogate(raw[i + 1]) ? 2 : 1;
            }
            count++;
        }
        return count == offset ? raw.Length : null;
    }

    // crengine's offset for a UTF-16 index in the piece's raw text. Inside a run of
    // whitespace it's just after the run's one space.
    public static int ToCrengine(XText piece, int rawIndex)
    {
        string raw = piece.Value;
        bool pre = piece.Parent != null && InPre(piece.Parent);
        int end = Math.Clamp(rawIndex, 0, raw.Length);
        int i = Skipped(piece, pre);
        int count = 0;
        while (i < end)
        {
            if (!pre && IsSpace(raw[i]))
            {
                while (i < end && IsSpace(raw[i]))
                {
                    i++;
                }
            }
            else
            {
                i += char.IsHighSurrogate(raw[i]) && i + 1 < raw.Length && char.IsLowSurrogate(raw[i + 1]) ? 2 : 1;
            }
            count++;
        }
        return count;
    }

    // Characters at the start of the raw text crengine never shows: a newline right after
    // <pre> (in its first piece).
    private static int Skipped(XText piece, bool pre)
    {
        int skipped = 0;
        if (pre && piece.Parent != null && Name(piece.Parent) == "pre"
            && piece.Parent.Nodes().FirstOrDefault(n => n is XText || n is XElement) == piece)
        {
            string raw = piece.Value;
            skipped = raw.StartsWith("\r\n", StringComparison.Ordinal) ? 2 : raw.StartsWith('\n') ? 1 : 0;
        }
        return skipped;
    }

    private static bool IsBlockElement(XNode node)
    {
        return node is XElement element && IsBlock(element);
    }

    private static bool IsBlank(string text)
    {
        foreach (char c in text)
        {
            if (!IsSpace(c))
            {
                return false;
            }
        }
        return true;
    }

    private static bool IsSpace(char c)
    {
        return c == ' ' || c == '\t' || c == '\n' || c == '\r';
    }
}

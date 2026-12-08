using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace Armaria.Server.Positions;

// The web reader's EPUB positions: EPUB CFIs as foliate-js writes and reads them
// (src/Armaria.Web/src/vendor/foliate-js/epubcfi.js). "epubcfi(/6/18!/4/2/6/1:96)": spine
// item 18/2 - 1, then steps from the chapter's <html>. A step's even index is an element
// (2 = the first), an odd one the text between elements; only elements and text/CDATA
// count, so comments vanish and the text around them is one piece, offset in UTF-16. The
// reader saves a page as a range ("/4,/2,/18/1:178"); its start is the place.
public static class Cfi
{
    // The spine index and the steps inside the chapter (index and offset) of a CFI, or of a
    // range's start. False for anything else.
    public static bool TryParse(string cfi, out int spineIndex, out List<(int Index, int? Offset)> steps)
    {
        spineIndex = -1;
        steps = null;
        if (cfi == null || !cfi.StartsWith("epubcfi(", StringComparison.Ordinal) || !cfi.EndsWith(')'))
        {
            return false;
        }
        string inner = cfi.Substring("epubcfi(".Length, cfi.Length - "epubcfi(".Length - 1);
        // A range: parent,start,end. Assertions ([...]) may hold escaped commas; drop them first.
        inner = StripAssertions(inner);
        string[] range = inner.Split(',');
        string path = range.Length == 3 ? range[0] + range[1] : range.Length == 1 ? range[0] : null;
        string[] parts = path?.Split('!');
        if (parts == null || parts.Length != 2)
        {
            return false;
        }
        List<(int, int?)> spine = Steps(parts[0]);
        steps = Steps(parts[1]);
        if (spine == null || steps == null || spine.Count != 2 || spine[0].Item1 != 6 || spine[1].Item1 < 2 || spine[1].Item1 % 2 != 0)
        {
            return false;
        }
        spineIndex = spine[1].Item1 / 2 - 1;
        return steps.Count > 0;
    }

    // "epubcfi(/6/N!/4/2/1:12)" for a place in the chapter at `spineIndex`: a text node and a
    // UTF-16 offset in it, or an element's start (text null).
    public static string Format(int spineIndex, XElement element, XText text, int offset)
    {
        List<string> parts = new List<string>();
        XNode node = (XNode)text ?? element;
        string tail = "";
        if (text != null)
        {
            (int chunk, int before) = TextIndex(text);
            parts.Add(chunk.ToString(CultureInfo.InvariantCulture));
            tail = ":" + (before + offset).ToString(CultureInfo.InvariantCulture);
            node = text.Parent;
        }
        for (XElement e = node as XElement; e != null && e.Parent != null; e = e.Parent)
        {
            parts.Add((2 * (e.ElementsBeforeSelf().Count() + 1)).ToString(CultureInfo.InvariantCulture));
        }
        parts.Reverse();
        StringBuilder cfi = new StringBuilder("epubcfi(/6/").Append((2 * (spineIndex + 1)).ToString(CultureInfo.InvariantCulture)).Append('!');
        foreach (string part in parts)
        {
            cfi.Append('/').Append(part);
        }
        return cfi.Append(tail).Append(')').ToString();
    }

    // Where steps land in a chapter: an element (text null), or a text node and a UTF-16
    // offset in it. Null when a step points nowhere; an offset past its piece is clamped to
    // the piece's end.
    public static (XElement Element, XText Text, int Offset)? Resolve(XDocument chapter, List<(int Index, int? Offset)> steps)
    {
        XElement current = chapter.Root;
        for (int s = 0; s < steps.Count; s++)
        {
            (int index, int? offset) = steps[s];
            if (index % 2 == 0)
            {
                XElement child = index >= 2 ? current.Elements().Skip(index / 2 - 1).FirstOrDefault() : null;
                if (child == null)
                {
                    return null;
                }
                current = child;
                if (s == steps.Count - 1)
                {
                    return (current, null, 0);
                }
            }
            else
            {
                // Text after the (index - 1) / 2-th element: its pieces as one.
                if (s != steps.Count - 1)
                {
                    return null;
                }
                List<XText> chunk = Chunk(current, (index - 1) / 2);
                int remaining = offset ?? 0;
                foreach (XText piece in chunk)
                {
                    if (remaining <= piece.Value.Length)
                    {
                        return (current, piece, remaining);
                    }
                    remaining -= piece.Value.Length;
                }
                return chunk.Count > 0 ? (current, chunk[^1], chunk[^1].Value.Length) : (current, null, 0);
            }
        }
        return (current, null, 0);
    }

    // The text nodes between element `after` and the next (after = 0: before the first).
    private static List<XText> Chunk(XElement parent, int after)
    {
        List<XText> chunk = new List<XText>();
        int elements = 0;
        foreach (XNode node in parent.Nodes())
        {
            if (node is XElement)
            {
                elements++;
            }
            else if (node is XText text && elements == after)
            {
                chunk.Add(text);
            }
        }
        return chunk;
    }

    // A text node's odd step and the UTF-16 length of the pieces before it in its chunk.
    private static (int Index, int Before) TextIndex(XText text)
    {
        int elements = 0;
        int before = 0;
        foreach (XNode node in text.Parent.Nodes())
        {
            if (node == text)
            {
                break;
            }
            if (node is XElement)
            {
                elements++;
                before = 0;
            }
            else if (node is XText other)
            {
                before += other.Value.Length;
            }
        }
        return (2 * elements + 1, before);
    }

    // "/4/2[intro]/1:12" into steps; null if it isn't one.
    private static List<(int, int?)> Steps(string path)
    {
        List<(int, int?)> steps = new List<(int, int?)>();
        foreach (string part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            string step = part;
            int? offset = null;
            int colon = step.IndexOf(':');
            if (colon >= 0)
            {
                string number = new string(step.Substring(colon + 1).TakeWhile(char.IsAsciiDigit).ToArray());
                if (number.Length == 0)
                {
                    return null;
                }
                offset = int.Parse(number, NumberStyles.None, CultureInfo.InvariantCulture);
                step = step.Substring(0, colon);
            }
            string digits = new string(step.TakeWhile(char.IsAsciiDigit).ToArray());
            if (digits.Length == 0 || digits.Length != step.Length)
            {
                return null;
            }
            steps.Add((int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture), offset));
        }
        return steps;
    }

    // Removes [...] assertions (ids, text, side bias), honouring ^ escapes.
    private static string StripAssertions(string cfi)
    {
        StringBuilder text = new StringBuilder();
        bool inside = false;
        for (int i = 0; i < cfi.Length; i++)
        {
            char c = cfi[i];
            if (c == '^' && i + 1 < cfi.Length)
            {
                if (!inside)
                {
                    text.Append(cfi[i + 1]);
                }
                i++;
            }
            else if (c == '[')
            {
                inside = true;
            }
            else if (c == ']')
            {
                inside = false;
            }
            else if (!inside)
            {
                text.Append(c);
            }
        }
        return text.ToString();
    }
}

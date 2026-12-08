using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace Armaria.Server.Positions;

// Converts between KOReader's pointers and the web reader's CFIs within one chapter, by way
// of its XHTML. Our own code, from
// crengine's observed behaviour (CrengineText), checked against KOReader's own pointers.
public static class EpubPositions
{
    // Where a KOReader pointer lands in the chapter: an element (text null) or a text node
    // and a UTF-16 offset in it. Null when a step or the offset doesn't exist here.
    public static (XElement Element, XText Text, int Offset)? Locate(XDocument chapter, XPointer pointer)
    {
        XElement current = Body(chapter);
        if (current == null)
        {
            return null;
        }
        if (pointer.IsChapterStart)
        {
            return (current, null, 0);
        }
        foreach ((string name, int index) in pointer.Steps)
        {
            current = CrengineText.Child(current, name, index);
            if (current == null)
            {
                return null;
            }
        }
        if (pointer.Text == null)
        {
            return (current, null, 0);
        }
        List<XText> pieces = CrengineText.Pieces(current);
        if (pointer.Text.Value > pieces.Count)
        {
            return null;
        }
        XText piece = pieces[pointer.Text.Value - 1];
        int? raw = CrengineText.ToRaw(piece, pointer.Offset.Value);
        return raw == null ? null : (current, piece, raw.Value);
    }

    // The web reader's CFI for a KOReader pointer in chapter `spineIndex`; null when it
    // doesn't land anywhere here.
    public static string ToCfi(XDocument chapter, int spineIndex, XPointer pointer)
    {
        (XElement Element, XText Text, int Offset)? place = Locate(chapter, pointer);
        return place == null ? null : Cfi.Format(spineIndex, place.Value.Element, place.Value.Text, place.Value.Offset);
    }

    // How far through the chapter's text a pointer is, 0-1 (crengine's characters); null
    // when it doesn't land.
    public static double? Progression(XDocument chapter, XPointer pointer)
    {
        (XElement Element, XText Text, int Offset)? place = Locate(chapter, pointer);
        if (place == null)
        {
            return null;
        }
        int before = 0;
        int total = 0;
        bool reached = false;
        XNode target = (XNode)place.Value.Text ?? place.Value.Element;
        Count(Body(chapter), target, place.Value.Text == null ? 0 : CrengineText.ToCrengine(place.Value.Text, place.Value.Offset),
            ref before, ref total, ref reached);
        return total == 0 ? 0 : System.Math.Clamp((double)before / total, 0, 1);
    }

    // KOReader's pointer for a web reader CFI in chapter `spineIndex` (whose number in the
    // spine is fragment - 1): the exact character when the CFI lands on counted text, else
    // the element (its paragraph when it's in text KOReader drops), else the chapter start.
    public static string ToXPointer(XDocument chapter, int spineIndex, string cfi)
    {
        int fragment = spineIndex + 1;
        string chapterStart = XPointer.ChapterStart(fragment).Format(_ => 1, 1);
        XElement body = Body(chapter);
        if (body == null || !Cfi.TryParse(cfi, out int cfiSpine, out List<(int Index, int? Offset)> steps) || cfiSpine != spineIndex)
        {
            return chapterStart;
        }
        (XElement Element, XText Text, int Offset)? place = Cfi.Resolve(chapter, steps);
        if (place == null || !Under(place.Value.Element, body))
        {
            return chapterStart;
        }
        XElement element = place.Value.Element;
        XText text = place.Value.Text;
        if (text != null)
        {
            List<XText> pieces = CrengineText.Pieces(element);
            int k = pieces.IndexOf(text);
            if (k >= 0)
            {
                return Format(fragment, body, element, k + 1, pieces.Count, CrengineText.ToCrengine(text, place.Value.Offset));
            }
            // Whitespace KOReader drops: its element instead.
        }
        return element == body ? chapterStart : Format(fragment, body, element, null, 0, 0);
    }

    // The chapter's <body>, which KOReader's pointers start from.
    private static XElement Body(XDocument chapter)
    {
        return chapter?.Root?.Elements().FirstOrDefault(e => CrengineText.Name(e) == "body");
    }

    private static bool Under(XElement element, XElement body)
    {
        for (XElement e = element; e != null; e = e.Parent)
        {
            if (e == body)
            {
                return true;
            }
        }
        return false;
    }

    private static string Format(int fragment, XElement body, XElement element, int? piece, int pieces, int offset)
    {
        List<(string Name, int Index)> steps = new List<(string, int)>();
        List<int> namesakes = new List<int>();
        for (XElement e = element; e != body; e = e.Parent)
        {
            (int index, int count) = CrengineText.PlaceAmongNamesakes(e);
            steps.Add((CrengineText.Name(e), index));
            namesakes.Add(count);
        }
        steps.Reverse();
        namesakes.Reverse();
        XPointer pointer = new XPointer { Fragment = fragment, Steps = steps, Text = piece, Offset = piece == null ? null : offset };
        return pointer.Format(i => namesakes[i], pieces);
    }

    // Counts crengine's characters through the chapter in reading order: those before the
    // target (an element's start, or `offset` into a text piece) and all of them.
    private static void Count(XElement element, XNode target, int offset, ref int before, ref int total, ref bool reached)
    {
        if (element == target)
        {
            reached = true;
        }
        HashSet<XText> pieces = new HashSet<XText>(CrengineText.Pieces(element));
        foreach (XNode node in element.Nodes())
        {
            if (node is XElement child)
            {
                Count(child, target, offset, ref before, ref total, ref reached);
            }
            else if (node is XText text && pieces.Contains(text))
            {
                int length = CrengineText.Length(text);
                if (text == target)
                {
                    before += offset;
                    reached = true;
                }
                else if (!reached)
                {
                    before += length;
                }
                total += length;
            }
        }
    }
}

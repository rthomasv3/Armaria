using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using Armaria.Server.Formats.Epub;
using Armaria.Server.Formats.Models;
using Armaria.Server.Positions;
using Xunit;

namespace Armaria.UnitTests.Positions;

// Checks the converter against KOReader's own pointers for pointer-test.epub (our own text,
// built around the hard cases: whitespace, inline elements, <pre>, non-ASCII, nesting, loose
// text, comments, CDATA). Fixtures/koreader-pointers.json was recorded by running KOReader
// v2026.07.1's engine headlessly: every marker QZnn, the top of every page
// at two font sizes (what a sync push sends), and the start of every word.
//
// For each pointer: it must land on that text in the raw XHTML, and turned into the web
// reader's CFI and back it must come out as KOReader's exact string.
public sealed class KoReaderPointerOracleTests
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Positions", "Fixtures");
    private static readonly Lazy<Book> TestBook = new Lazy<Book>(() => new Book(Path.Combine(Folder, "pointer-test.epub")));

    public static TheoryData<string, string> Markers()
    {
        return Load("markers", "marker");
    }

    public static TheoryData<string, string> Words()
    {
        return Load("words", "word");
    }

    public static TheoryData<string, string> PageTops()
    {
        return Load("pages", "text");
    }

    [Theory]
    [MemberData(nameof(Markers))]
    public void Marker_LandsOnItself_AndRoundTripsExactly(string xpointer, string marker)
    {
        Check(xpointer, marker);
    }

    [Theory]
    [MemberData(nameof(Words))]
    public void WordStart_LandsOnTheWord_AndRoundTripsExactly(string xpointer, string word)
    {
        Check(xpointer, word);
    }

    [Theory]
    [MemberData(nameof(PageTops))]
    public void PageTop_LandsOnItsText_AndRoundTripsExactly(string xpointer, string text)
    {
        Check(xpointer, text.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0]);
    }

    private static void Check(string xpointer, string expected)
    {
        XPointer pointer = XPointer.Parse(xpointer);
        Assert.NotNull(pointer);
        XDocument chapter = TestBook.Value.Chapter(pointer.Fragment - 1);

        (XElement Element, XText Text, int Offset)? place = EpubPositions.Locate(chapter, pointer);
        Assert.True(place != null, $"{xpointer} lands nowhere");
        Assert.NotNull(place.Value.Text);
        string after = Collapse(place.Value.Text.Value.Substring(place.Value.Offset));
        string want = Clean(expected);
        Assert.True(after.StartsWith(want, StringComparison.Ordinal) || (after.Length < want.Length && want.StartsWith(after, StringComparison.Ordinal)),
            $"{xpointer}: expected \"{want}\", found \"{after.Substring(0, Math.Min(after.Length, 40))}\"");

        string cfi = EpubPositions.ToCfi(chapter, pointer.Fragment - 1, pointer);
        Assert.Equal(xpointer, EpubPositions.ToXPointer(chapter, pointer.Fragment - 1, cfi));
    }

    // Whitespace runs as one space, without soft hyphens or zero-width spaces (crengine's
    // word text leaves them out), from the first non-space.
    private static string Collapse(string raw)
    {
        string clean = Clean(raw);
        return string.Join(' ', clean.Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            + (clean.Length > 0 && char.IsWhiteSpace(clean[^1]) ? " " : "");
    }

    private static string Clean(string text)
    {
        return text.Replace("­", "").Replace("​", "").TrimStart();
    }

    private static TheoryData<string, string> Load(string list, string field)
    {
        TheoryData<string, string> data = new TheoryData<string, string>();
        // Each pair once: a chapter's first page starts at the same place at both font sizes.
        HashSet<(string, string)> seen = new HashSet<(string, string)>();
        using JsonDocument fixtures = JsonDocument.Parse(File.ReadAllText(Path.Combine(Folder, "koreader-pointers.json")));
        foreach (JsonElement entry in fixtures.RootElement.GetProperty(list).EnumerateArray())
        {
            (string, string) pair = (entry.GetProperty("xpointer").GetString(), entry.GetProperty(field).GetString());
            if (seen.Add(pair))
            {
                data.Add(pair.Item1, pair.Item2);
            }
        }
        return data;
    }

    private sealed class Book
    {
        private readonly string _path;
        private readonly List<string> _entries;
        private readonly Dictionary<int, XDocument> _chapters = new Dictionary<int, XDocument>();

        public Book(string path)
        {
            _path = path;
            using FileStream stream = File.OpenRead(path);
            BookFileInfo info = EpubReader.Read(stream);
            _entries = info.Resources.OrderBy(r => r.Index).Select(r => r.EntryName).ToList();
        }

        public XDocument Chapter(int spineIndex)
        {
            lock (_chapters)
            {
                if (!_chapters.TryGetValue(spineIndex, out XDocument chapter))
                {
                    using FileStream stream = File.OpenRead(_path);
                    chapter = EpubChapter.Load(stream, _entries[spineIndex]);
                    _chapters[spineIndex] = chapter;
                }
                return chapter;
            }
        }
    }
}

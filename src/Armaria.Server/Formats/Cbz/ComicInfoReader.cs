using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats.Models;

namespace Armaria.Server.Formats.Cbz;

// ComicInfo.xml (the Anansi schema, v1 to v2.1) into BookFileInfo. Element names are matched
// exactly, as the schema spells them; unknown elements are ignored.
public static class ComicInfoReader
{
    // The role is the element name; values are comma-separated names.
    private static readonly (string Element, string Role)[] People =
    {
        ("Writer", "aut"),
        ("Penciller", "pnc"),
        ("Inker", "ink"),
        ("Colorist", "clr"),
        ("Letterer", "ltr"),
        ("CoverArtist", "cov"),
        ("Editor", "edt"),
        ("Translator", "trl"),
    };

    public static void Read(XDocument document, BookFileInfo info, ComicPages pages)
    {
        XElement root = document.Root;
        if (root != null && root.Name.LocalName == "ComicInfo")
        {
            info.Title = Text(root, "Title");
            info.Description = MetadataText.HtmlToText(Text(root, "Summary"));
            info.Publisher = Text(root, "Publisher");
            info.Language = Text(root, "LanguageISO");
            if (int.TryParse(Text(root, "Year"), NumberStyles.None, CultureInfo.InvariantCulture, out int year) && year > 0)
            {
                info.PublishedYear = year;
            }

            info.Comic = new ComicInfoNames
            {
                Series = Text(root, "Series"),
                Volume = Text(root, "Volume"),
                Number = Text(root, "Number"),
            };
            if (string.Equals(Text(root, "Manga"), "YesAndRightToLeft", StringComparison.OrdinalIgnoreCase))
            {
                info.ReadingDirection = ReadingDirection.RightToLeft;
            }

            foreach ((string element, string role) in People)
            {
                foreach (string name in List(Text(root, element)))
                {
                    info.Contributors.Add(new ContributorInfo { Name = name, Role = role });
                }
            }
            info.Subjects.AddRange(List(Text(root, "Genre")));
            info.Subjects.AddRange(List(Text(root, "Tags")));

            // A comic's main series comes from its folder; only alternate series (a crossover
            // event, a story arc's series) are kept as series entries.
            AddAlternateSeries(info, Text(root, "AlternateSeries"), Text(root, "AlternateNumber"));
            ReadPages(root, pages);
        }
    }

    private static void AddAlternateSeries(BookFileInfo info, string names, string numbers)
    {
        List<string> series = List(names);
        List<string> positions = List(numbers);
        for (int i = 0; i < series.Count; i++)
        {
            double? position = null;
            if (i < positions.Count && double.TryParse(positions[i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double parsed))
            {
                position = parsed;
            }
            if (!info.Series.Exists(s => string.Equals(s.Name, series[i], StringComparison.OrdinalIgnoreCase)))
            {
                info.Series.Add(new SeriesInfo { Name = series[i], Position = position });
            }
        }
    }

    // <Pages><Page Image="8" DoublePage="True" Type="FrontCover"/></Pages>: Image is the page's
    // index in the archive's page order.
    private static void ReadPages(XElement root, ComicPages pages)
    {
        XElement list = root.Element("Pages");
        foreach (XElement page in list?.Elements("Page") ?? Enumerable.Empty<XElement>())
        {
            if (int.TryParse((string)page.Attribute("Image"), NumberStyles.None, CultureInfo.InvariantCulture, out int image))
            {
                if (string.Equals((string)page.Attribute("DoublePage"), "true", StringComparison.OrdinalIgnoreCase))
                {
                    pages.DoublePages.Add(image);
                }
                // Type can list several values ("FrontCover Story"); the first front cover wins.
                string type = (string)page.Attribute("Type") ?? "";
                if (pages.FrontCover == null
                    && type.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("FrontCover", StringComparer.OrdinalIgnoreCase))
                {
                    pages.FrontCover = image;
                }
            }
        }
    }

    private static string Text(XElement root, string name)
    {
        return MetadataText.Clean((string)root.Element(name));
    }

    // "Kentaro Miura, Studio Gaga" -> two names; empty pieces dropped, duplicates kept once.
    private static List<string> List(string text)
    {
        List<string> values = new List<string>();
        foreach (string piece in (text ?? "").Split(','))
        {
            string value = MetadataText.Clean(piece);
            if (value != null && !values.Exists(v => string.Equals(v, value, StringComparison.OrdinalIgnoreCase)))
            {
                values.Add(value);
            }
        }
        return values;
    }
}

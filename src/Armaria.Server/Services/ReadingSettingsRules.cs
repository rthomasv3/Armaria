using System;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services;


// The reader's settings: the values
// each one takes and the defaults every device starts from. One set of defaults for every
// screen size; the reader applies margins and two-page spreads to the width it has. PDFs
// share all but their own layout and Dark pages; comics all but their
// direction (for comics that don't set one), layout and Shift by one.
public static class ReadingSettingsRules
{
    public static readonly string[] Themes = { "light", "sepia", "dark", "black" };
    // The bundled reading fonts (Source Serif 4 first, the default) and the book's own.
    public static readonly string[] Fonts =
    {
        "source-serif", "literata", "crimson-pro", "eb-garamond", "libertinus-serif", "stix-two-text",
        "atkinson-hyperlegible", "source-sans", "inter", "lexend", "opendyslexic", "book",
    };
    public static readonly string[] Spacings = { "tight", "normal", "loose" };
    public static readonly string[] MarginChoices = { "narrow", "normal", "wide" };
    public static readonly string[] Alignments = { "left", "justify", "book" };
    public static readonly string[] Layouts = { "pages", "scroll" };
    public static readonly string[] Directions = { "ltr", "rtl" };
    public const int MinTint = 0;
    public const int MaxTint = 100;
    public const int MinSize = 70;
    public const int MaxSize = 200;

    // What a device uses until it saves its own; the theme follows the app's.
    public static ReadingSettingsData Defaults(long deviceId)
    {
        return new ReadingSettingsData
        {
            DeviceId = deviceId,
            Theme = null,
            Tint = 0,
            Font = "source-serif",
            Size = 100,
            Spacing = "normal",
            Margins = "normal",
            Align = "left",
            Hyphenate = true,
            Layout = "pages",
            Spreads = true,
            Animated = true,
            ShowTime = true,
            ShowPercent = true,
            ShowBar = true,
            PdfLayout = "pages",
            PdfDarkPages = true,
            ComicDirection = "ltr",
            ComicLayout = "pages",
            ComicShift = false,
            UpdatedAt = 0,
        };
    }

    // What's wrong with these settings, for the problem response, or null when they're fine.
    public static string Problem(ReadingSettingsData settings)
    {
        string problem = null;
        if (settings.Theme != null && !IsOneOf(settings.Theme, Themes))
        {
            problem = List("theme", Themes) + ", or null to follow the app";
        }
        else if (settings.Tint < MinTint || settings.Tint > MaxTint)
        {
            problem = $"tint is {MinTint} to {MaxTint}";
        }
        else if (!IsOneOf(settings.Font, Fonts))
        {
            problem = List("font", Fonts);
        }
        else if (settings.Size < MinSize || settings.Size > MaxSize)
        {
            problem = $"size is {MinSize} to {MaxSize} (percent)";
        }
        else if (!IsOneOf(settings.Spacing, Spacings))
        {
            problem = List("spacing", Spacings);
        }
        else if (!IsOneOf(settings.Margins, MarginChoices))
        {
            problem = List("margins", MarginChoices);
        }
        else if (!IsOneOf(settings.Align, Alignments))
        {
            problem = List("align", Alignments);
        }
        else if (!IsOneOf(settings.Layout, Layouts))
        {
            problem = List("layout", Layouts);
        }
        else if (!IsOneOf(settings.PdfLayout, Layouts))
        {
            problem = List("pdfLayout", Layouts);
        }
        else if (!IsOneOf(settings.ComicDirection, Directions))
        {
            problem = List("comicDirection", Directions);
        }
        else if (!IsOneOf(settings.ComicLayout, Layouts))
        {
            problem = List("comicLayout", Layouts);
        }
        return problem;
    }

    private static bool IsOneOf(string value, string[] allowed)
    {
        return value != null && Array.IndexOf(allowed, value) >= 0;
    }

    private static string List(string name, string[] allowed)
    {
        return $"{name} is one of {string.Join(", ", allowed)}";
    }
}

using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// One device's reading settings.
[GaldrJsonSerializable]
public sealed class ReadingSettingsResponse
{
    // "light", "sepia", "dark" or "black"; null follows the app's light / dark.
    public string Theme { get; set; }
    // 0-100: the warm tint over the screen.
    public int Tint { get; set; }
    // "source-serif" (default), "literata", "crimson-pro", "eb-garamond", "libertinus-serif",
    // "stix-two-text", "atkinson-hyperlegible", "source-sans", "inter", "lexend",
    // "opendyslexic", or "book" (the book's own).
    public string Font { get; set; }
    // Percent of the base text size, 70-200.
    public int Size { get; set; }
    // "tight", "normal" or "loose".
    public string Spacing { get; set; }
    // "narrow", "normal" or "wide".
    public string Margins { get; set; }
    // "left", "justify" or "book" (the book's own).
    public string Align { get; set; }
    public bool Hyphenate { get; set; }
    // "pages" or "scroll".
    public string Layout { get; set; }
    // Two pages side by side where the page is wider than tall.
    public bool Spreads { get; set; }
    public bool Animated { get; set; }
    // The reading status: time left in the chapter, the percentage, the thin bar.
    public bool ShowTime { get; set; }
    public bool ShowPercent { get; set; }
    public bool ShowBar { get; set; }
    // PDFs' own layout, "pages" or "scroll" (everything else is shared with books).
    public string PdfLayout { get; set; }
    // PDFs: pages inverted in the Dark and Black themes; off, they show as printed, dimmed.
    public bool PdfDarkPages { get; set; }
    // Comics: "ltr" or "rtl" for comics that don't set their own direction.
    public string ComicDirection { get; set; }
    // Comics' own layout, "pages" or "scroll" (two pages side by side is the shared Spreads).
    public string ComicLayout { get; set; }
    // Comics: with two pages side by side, page 2 alone too, pairing the rest one later.
    public bool ComicShift { get; set; }
    // When this device saved them; null for the defaults (nothing saved yet).
    public long? UpdatedAt { get; set; }
}

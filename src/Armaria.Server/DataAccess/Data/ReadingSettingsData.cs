namespace Armaria.Server.DataAccess.Data;

// One app device's reading settings (the reading_settings table). The text values are the
// columns' own ('sepia', 'tight', 'justify', ...), checked by ReadingSettingsValues; the API
// uses the same words.
public sealed class ReadingSettingsData
{
    public long DeviceId { get; set; }
    // 'light' | 'sepia' | 'dark' | 'black'; null follows the app's light / dark.
    public string Theme { get; set; }
    // 0-100: how warm the tint over the screen is.
    public int Tint { get; set; }
    // A bundled font's key, or 'book' (the book's own).
    public string Font { get; set; }
    // Percent of the base text size, 70-200.
    public int Size { get; set; }
    // 'tight' | 'normal' | 'loose'
    public string Spacing { get; set; }
    // 'narrow' | 'normal' | 'wide'
    public string Margins { get; set; }
    // 'left' | 'justify' | 'book'
    public string Align { get; set; }
    public bool Hyphenate { get; set; }
    // 'pages' | 'scroll'
    public string Layout { get; set; }
    public bool Spreads { get; set; }
    public bool Animated { get; set; }
    public bool ShowTime { get; set; }
    public bool ShowPercent { get; set; }
    public bool ShowBar { get; set; }
    // PDFs' own layout, 'pages' | 'scroll' (the rest is shared with books).
    public string PdfLayout { get; set; }
    // PDFs: pages inverted in the Dark and Black themes (off: as printed, dimmed).
    public bool PdfDarkPages { get; set; }
    // Comics: the direction for those that don't set their own, 'ltr' | 'rtl'.
    public string ComicDirection { get; set; }
    // Comics' own layout, 'pages' | 'scroll' (spreads come from the shared Spreads).
    public string ComicLayout { get; set; }
    // Comics: with two pages side by side, page 2 alone too, pairing the rest one later.
    public bool ComicShift { get; set; }
    // When they were saved; 0 for the defaults (nothing saved yet).
    public long UpdatedAt { get; set; }
}

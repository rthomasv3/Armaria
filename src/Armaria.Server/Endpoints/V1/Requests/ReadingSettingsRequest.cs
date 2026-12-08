using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

// This device's whole set of reading settings (every field but theme is required; a null
// theme follows the app). The values are ReadingSettingsRules'.
[GaldrJsonSerializable]
public sealed class ReadingSettingsRequest
{
    public string Theme { get; set; }
    public int? Tint { get; set; }
    public string Font { get; set; }
    public int? Size { get; set; }
    public string Spacing { get; set; }
    public string Margins { get; set; }
    public string Align { get; set; }
    public bool? Hyphenate { get; set; }
    public string Layout { get; set; }
    public bool? Spreads { get; set; }
    public bool? Animated { get; set; }
    public bool? ShowTime { get; set; }
    public bool? ShowPercent { get; set; }
    public bool? ShowBar { get; set; }
    public string PdfLayout { get; set; }
    public bool? PdfDarkPages { get; set; }
    public string ComicDirection { get; set; }
    public string ComicLayout { get; set; }
    public bool? ComicShift { get; set; }
}

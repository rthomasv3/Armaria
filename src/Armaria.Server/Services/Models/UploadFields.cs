using System.Collections.Generic;

namespace Armaria.Server.Services.Models;

// What identifies an upload, as the file says or as the uploader corrected it. It names the
// file and its folder, and becomes the new book's details. Books libraries use the title,
// authors and series; Comics libraries the comic series, kind and number.
public sealed class UploadFields
{
    public string Title { get; set; }
    public List<string> Authors { get; set; } = new List<string>();
    public List<SeriesEdit> Series { get; set; } = new List<SeriesEdit>();
    // Empty for the usual edition.
    public string Edition { get; set; }

    public string ComicSeries { get; set; }
    public UploadComicKind Kind { get; set; } = UploadComicKind.None;
    // As typed ("3", "10.5"); empty with Kind None.
    public string Number { get; set; }
}

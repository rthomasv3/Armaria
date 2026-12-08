using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// The comic reader's page list, fetched once on open.
[GaldrJsonSerializable]
public sealed class ComicPagesResponse
{
    // "ltr", "rtl" or "vertical": the book's, else its series edition's; null = the
    // device setting.
    public string ReadingDirection { get; set; }
    // In reading order; a page's index is its position here.
    public List<ComicPageResponse> Pages { get; set; }
}

[GaldrJsonSerializable]
public sealed class ComicPageResponse
{
    // The image's path inside the zip ("/" separators), so a downloaded CBZ can be read
    // page by page in the same order.
    public string Entry { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    // A two-page spread (ComicInfo's DoublePage).
    public bool DoublePage { get; set; }
}

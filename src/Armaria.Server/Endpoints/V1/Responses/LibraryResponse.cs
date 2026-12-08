using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// One library as the app API shows it. The root folder path is deliberately left out:
// it's a server detail, not something every user needs to see.
[GaldrJsonSerializable]
public sealed class LibraryResponse
{
    public long Id { get; set; }
    public string Name { get; set; }
    // "books" or "comics" (a string, since GaldrJson writes enums as numbers).
    public string Type { get; set; }
    // The library list only: books the signed-in user can see, and up to four of their
    // 300 px covers (newest first) for the card's collage.
    public int? BookCount { get; set; }
    public List<string> CoverUrls { get; set; }
}

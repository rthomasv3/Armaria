using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class CoverOptionsResponse
{
    // The cover in use (600 px), or null for the title-card placeholder.
    public string CurrentCoverUrl { get; set; }
    // embedded, online or upload; null with no cover.
    public string CurrentSource { get; set; }
    // The cover inside the edition's file, served by GET .../covers/embedded; null when
    // its files have none.
    public string EmbeddedCoverUrl { get; set; }
    // The edition's own covers first, then other editions' of the same work.
    public List<CoverOptionResponse> OpenLibrary { get; set; }
    // The edition has an ISBN or match to ask with, but Open Library couldn't be reached.
    public bool OpenLibraryUnavailable { get; set; }
}

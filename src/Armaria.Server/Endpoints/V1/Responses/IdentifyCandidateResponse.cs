using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// A work and its best-matching edition. Send editionKey to POST .../identify to apply it.
[GaldrJsonSerializable]
public sealed class IdentifyCandidateResponse
{
    public string Source { get; set; }
    public string EditionKey { get; set; }
    public string Title { get; set; }
    public string Subtitle { get; set; }
    public List<string> Authors { get; set; }
    public int? PublishedYear { get; set; }
    public string Publisher { get; set; }
    public string Isbn { get; set; }
    // A small preview straight from Open Library (covers.openlibrary.org), or null.
    public string CoverPreviewUrl { get; set; }
}

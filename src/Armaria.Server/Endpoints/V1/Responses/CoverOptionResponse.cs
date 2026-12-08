using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class CoverOptionResponse
{
    // Send as coverId to PUT .../cover.
    public string CoverId { get; set; }
    // This edition's own cover; false = another edition of the same work.
    public bool FromEdition { get; set; }
    // A preview straight from Open Library (covers.openlibrary.org).
    public string PreviewUrl { get; set; }
}

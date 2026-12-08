using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

[GaldrJsonSerializable]
public sealed class SetCoverRequest
{
    // "embedded" (the cover inside the edition's file) or "openlibrary".
    public string Source { get; set; }
    // For "openlibrary": a coverId from GET .../covers.
    public string CoverId { get; set; }
}

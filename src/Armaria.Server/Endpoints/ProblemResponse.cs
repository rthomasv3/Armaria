using GaldrJson;

namespace Armaria.Server.Endpoints;

// The RFC 9457 problem details shape, as our own GaldrJson-serializable class: GaldrJson
// can't serialize ASP.NET's ProblemDetails (it only knows attributed types), so
// ProblemJsonWriter converts to this. Unversioned - every API area shares it.
[GaldrJsonSerializable]
public sealed class ProblemResponse
{
    public string Type { get; set; }
    public string Title { get; set; }
    public int Status { get; set; }
    public string Detail { get; set; }
    // Stable machine-readable reason ("invalid-credentials"); title and detail may change.
    public string Code { get; set; }
}

using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class FacetResponse
{
    public string Name { get; set; }
    public int Count { get; set; }
}

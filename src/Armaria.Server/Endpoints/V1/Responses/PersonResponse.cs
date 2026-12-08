using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class PersonResponse
{
    public long Id { get; set; }
    public string Name { get; set; }
}

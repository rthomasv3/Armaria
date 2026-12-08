using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class DeviceResponse
{
    public long Id { get; set; }
    public string Name { get; set; }
    // "app" or "ereader".
    public string Type { get; set; }
}

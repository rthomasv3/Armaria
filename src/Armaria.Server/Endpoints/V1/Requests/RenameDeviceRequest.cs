using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

[GaldrJsonSerializable]
public sealed class RenameDeviceRequest
{
    public string Name { get; set; }
}

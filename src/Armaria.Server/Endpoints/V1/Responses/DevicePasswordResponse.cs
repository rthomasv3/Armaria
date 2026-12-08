using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// An e-reader and its device password, which is only ever sent this once (the server keeps
// a hash).
[GaldrJsonSerializable]
public sealed class DevicePasswordResponse
{
    public DeviceDetailsResponse Device { get; set; }
    // Four lowercase words separated by spaces.
    public string Password { get; set; }
}

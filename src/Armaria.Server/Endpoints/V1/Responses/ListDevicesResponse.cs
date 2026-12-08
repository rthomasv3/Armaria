using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class ListDevicesResponse
{
    // This device first, then the most recently used.
    public List<DeviceDetailsResponse> Devices { get; set; }
}

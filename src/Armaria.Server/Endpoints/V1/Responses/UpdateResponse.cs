using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class UpdateResponse
{
    // Null when no release newer than this server is known.
    public AvailableUpdateResponse Available { get; set; }
}

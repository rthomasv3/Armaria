using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class SetupStatusResponse
{
    // True until the first admin exists.
    public bool Required { get; set; }
}

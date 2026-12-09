using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class AvailableUpdateResponse
{
    // "1.2.0".
    public string Version { get; set; }
    // The release's page on GitHub, with its notes.
    public string Url { get; set; }
}

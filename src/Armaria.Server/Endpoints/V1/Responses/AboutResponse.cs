using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class AboutResponse
{
    // From <Version> in src/Directory.Build.props ("0.1.0").
    public string Version { get; set; }
}

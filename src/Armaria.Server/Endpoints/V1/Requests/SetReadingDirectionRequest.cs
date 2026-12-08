using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

[GaldrJsonSerializable]
public sealed class SetReadingDirectionRequest
{
    // "ltr", "rtl", "vertical", or null to clear it.
    public string ReadingDirection { get; set; }
}

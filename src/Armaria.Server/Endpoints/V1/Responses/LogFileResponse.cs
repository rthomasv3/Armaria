using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class LogFileResponse
{
    // armaria-2026-11-27.log
    public string Name { get; set; }
    public long SizeBytes { get; set; }
    // Unix milliseconds UTC.
    public long ModifiedAt { get; set; }
}

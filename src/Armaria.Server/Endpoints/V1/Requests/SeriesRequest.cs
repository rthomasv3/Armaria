using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

[GaldrJsonSerializable]
public sealed class SeriesRequest
{
    public string Name { get; set; }
    // 1, 2.5, 0; null = in the series with no position.
    public double? Position { get; set; }
}

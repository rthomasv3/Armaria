using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class BookSeriesResponse
{
    // The series page's id.
    public long Id { get; set; }
    public string Name { get; set; }
    // Null = in the series with no position.
    public double? Position { get; set; }
}

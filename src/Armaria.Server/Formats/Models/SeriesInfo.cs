namespace Armaria.Server.Formats.Models;

public sealed class SeriesInfo
{
    public string Name { get; set; }
    // 1, 2.5, 0; null = in the series with no position.
    public double? Position { get; set; }
}

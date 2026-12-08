namespace Armaria.Server.DataAccess.Data;

// Where a comic book sits, read from its path by the Comics naming convention: its series and
// series edition (found or created by name, ignoring case) and its numbers.
public sealed class ComicPlacementData
{
    public string SeriesName { get; set; }
    public string SeriesSortName { get; set; }
    public string SeriesEditionName { get; set; } = "Standard";
    // Both null: the book goes in the series' Specials.
    public double? VolumeNumber { get; set; }
    public VolumeKind? VolumeKind { get; set; }
    public double? ChapterNumber { get; set; }
}

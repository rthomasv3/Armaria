namespace Armaria.Server.DataAccess.Data;

// Where a comic sits in its series, for its book page.
public sealed class ComicPlaceData
{
    public long SeriesId { get; set; }
    public string SeriesName { get; set; }
    // Visible books in the whole series (every series edition, Specials too): 1 = a one-shot.
    public int SeriesBookCount { get; set; }
    public long SeriesEditionId { get; set; }
    public string SeriesEditionName { get; set; }
    // Both numbers null: a Special.
    public double? VolumeNumber { get; set; }
    public VolumeKind? VolumeKind { get; set; }
    public double? ChapterNumber { get; set; }
    // The book's own (from ComicInfo, or edited) and its series edition's; null = not set.
    public ReadingDirection? ReadingDirection { get; set; }
    public ReadingDirection? SeriesEditionReadingDirection { get; set; }
    // The visible numbered books just before and after it in the same series edition; null
    // at either end, and for Specials.
    public ComicNeighbourData Previous { get; set; }
    public ComicNeighbourData Next { get; set; }
}

public sealed class ComicNeighbourData
{
    public long Id { get; set; }
    public double? VolumeNumber { get; set; }
    public VolumeKind? VolumeKind { get; set; }
    public double? ChapterNumber { get; set; }
}

namespace Armaria.Server.DataAccess.Data;

// An existing comic book and where its files now say it belongs.
public sealed class ComicBookPlacement
{
    public long BookId { get; set; }
    public ComicPlacementData Placement { get; set; }
}

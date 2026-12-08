namespace Armaria.Server.DataAccess.Data;

// A genre or tag and how many of the user's visible books carry it.
public sealed class FacetData
{
    public string Name { get; set; }
    public int Count { get; set; }
}

namespace Armaria.Server.Services.Models;

// One page of a library search: the text typed, the kinds to look in, and the slice.
public sealed class SearchQuery
{
    public string Text { get; set; }
    public SearchKinds Kinds { get; set; } = SearchKinds.All;
    public int Offset { get; set; }
    public int Limit { get; set; } = 50;
}

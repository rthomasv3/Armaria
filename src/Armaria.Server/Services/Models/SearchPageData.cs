using System.Collections.Generic;

namespace Armaria.Server.Services.Models;

// One slice of a library search's results, and how many there are in all (visible ones only).
public sealed class SearchPageData
{
    public int Total { get; set; }
    public List<SearchHitData> Hits { get; } = new List<SearchHitData>();
}

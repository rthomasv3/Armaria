using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// Everything about one book that a user can see: its shared metadata plus the editions
// visible to them.
public sealed class BookDetailsData
{
    public long Id { get; set; }
    public long LibraryId { get; set; }
    public string Title { get; set; }
    public string SortTitle { get; set; }
    public string Subtitle { get; set; }
    public string Description { get; set; }
    // In display order; SortName is the person's.
    public List<ContributorData> Contributors { get; } = new List<ContributorData>();
    public List<SeriesEntryData> Series { get; } = new List<SeriesEntryData>();
    public List<string> Genres { get; } = new List<string>();
    public List<string> Tags { get; } = new List<string>();
    public List<EditionDetailsData> Editions { get; } = new List<EditionDetailsData>();
    public long UpdatedAt { get; set; }
    // Comics only: its series, series edition, numbers and neighbours.
    public ComicPlaceData Comic { get; set; }
}

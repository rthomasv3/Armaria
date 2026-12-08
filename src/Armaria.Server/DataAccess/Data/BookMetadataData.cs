using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// A book's editable metadata, already validated and normalized by the service. Saving it
// replaces the book's title fields, contributors, series, genres and tags.
public sealed class BookMetadataData
{
    public string Title { get; set; }
    public string SortTitle { get; set; }
    public string Subtitle { get; set; }
    public string Description { get; set; }
    public List<ContributorData> Contributors { get; } = new List<ContributorData>();
    public List<SeriesEntryData> Series { get; } = new List<SeriesEntryData>();
    public List<string> Genres { get; } = new List<string>();
    public List<string> Tags { get; } = new List<string>();
    // Comics only; null leaves the comic fields unchanged (and books ignore it).
    public ComicMetadataData Comic { get; set; }
}

public sealed class ComicMetadataData
{
    public double? VolumeNumber { get; set; }
    public double? ChapterNumber { get; set; }
    public ReadingDirection? ReadingDirection { get; set; }
}

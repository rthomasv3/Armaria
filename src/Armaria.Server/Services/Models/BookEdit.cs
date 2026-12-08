using System.Collections.Generic;

namespace Armaria.Server.Services.Models;

// A book's metadata as the user (or Identify) wants it, before validation. It replaces
// everything: null lists count as empty.
public sealed class BookEdit
{
    public string Title { get; set; }
    // Empty = computed from the title ("The Way of Kings" -> "Way of Kings, The").
    public string SortTitle { get; set; }
    public string Subtitle { get; set; }
    public string Description { get; set; }
    public List<ContributorEdit> Contributors { get; set; }
    public List<SeriesEdit> Series { get; set; }
    public List<string> Genres { get; set; }
    public List<string> Tags { get; set; }
    // Comics only; null leaves them unchanged.
    public ComicEdit Comic { get; set; }
}

public sealed class ComicEdit
{
    public double? VolumeNumber { get; set; }
    public double? ChapterNumber { get; set; }
    // "ltr", "rtl", "vertical" or null.
    public string ReadingDirection { get; set; }
}

public sealed class ContributorEdit
{
    public string Name { get; set; }
    // A MARC relator code: aut, ill, trl...
    public string Role { get; set; }
}

public sealed class SeriesEdit
{
    public string Name { get; set; }
    public double? Position { get; set; }
}

using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

// Replaces all of a book's metadata: anything left out (or null) is cleared.
[GaldrJsonSerializable]
public sealed class UpdateBookRequest
{
    public string Title { get; set; }
    // Empty = computed from the title.
    public string SortTitle { get; set; }
    public string Subtitle { get; set; }
    public string Description { get; set; }
    public List<ContributorRequest> Contributors { get; set; }
    public List<SeriesRequest> Series { get; set; }
    public List<string> Genres { get; set; }
    public List<string> Tags { get; set; }
    // Comics only; null leaves the comic fields as they are.
    public ComicEditRequest Comic { get; set; }
}

// A comic's numbers and reading direction. Both numbers null makes it a Special; a number
// on a Special moves it into the main order.
[GaldrJsonSerializable]
public sealed class ComicEditRequest
{
    public double? VolumeNumber { get; set; }
    public double? ChapterNumber { get; set; }
    // "ltr", "rtl", "vertical", or null (not set: the series edition's, else the device's).
    public string ReadingDirection { get; set; }
}

using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class BookSummaryResponse
{
    public long Id { get; set; }
    public string Title { get; set; }
    // The 300 px cover (/covers/<id>-300.jpg); null = draw the title-card placeholder.
    public string CoverUrl { get; set; }
    // The cover's full size: its shape, for laying it out before the image loads.
    public int? CoverWidth { get; set; }
    public int? CoverHeight { get; set; }
    public List<string> Authors { get; set; }
    public List<BookSeriesResponse> Series { get; set; }
    // All of its files are missing (only listed with includeMissing=true).
    public bool Missing { get; set; }
    // Grouped listings: the key of the group this row is in (BookGroupResponse.Key).
    public string GroupKey { get; set; }
    // This user's reading status: "unread", "in_progress" or "finished".
    public string Status { get; set; }
    // 0-1 through the edition read last; null with no position, or before a MOBI / AZW3
    // file has been opened in the web reader.
    public double? Progress { get; set; }
}

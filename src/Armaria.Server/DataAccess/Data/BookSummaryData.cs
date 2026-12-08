using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// A book as listed: enough for a row or tile.
public sealed class BookSummaryData
{
    public long Id { get; set; }
    public string Title { get; set; }
    public string SortTitle { get; set; }
    // The cover of the first edition this user can see that has a processed one (its sizes
    // made); null = no cover yet.
    public string CoverPublicId { get; set; }
    // The cover's full size, so the grid can lay it out before the image loads.
    public int? CoverWidth { get; set; }
    public int? CoverHeight { get; set; }
    // Every file this user could open is missing (only listed when asked for).
    public bool Missing { get; set; }
    // Author-role people, in display order.
    public List<string> Authors { get; } = new List<string>();
    public List<SeriesEntryData> Series { get; } = new List<SeriesEntryData>();
    // Grouped listings: the group this row belongs to (BookGroupData.Key).
    public string GroupKey { get; set; }
    // This user's reading status (Unread when never touched or marked unread).
    public ReadingStatus Status { get; set; }
    // 0-1 through the most recently read edition; null when there's no position or the
    // server can't work one out yet (a MOBI / AZW3 file never opened in the web reader).
    public double? Progress { get; set; }
}

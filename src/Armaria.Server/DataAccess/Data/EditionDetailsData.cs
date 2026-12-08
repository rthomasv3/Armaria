using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

public sealed class EditionDetailsData
{
    public EditionData Edition { get; set; }
    // Null until the cover's sizes are made (or when there's none).
    public string CoverPublicId { get; set; }
    // Where the cover came from; null when there's none (or it isn't processed yet).
    public CoverSource? CoverSource { get; set; }
    // The original cover's size in px (its shape); null with no cover.
    public int? CoverWidth { get; set; }
    public int? CoverHeight { get; set; }
    // Its files, by file id.
    public List<EditionFileSummaryData> Files { get; } = new List<EditionFileSummaryData>();
}

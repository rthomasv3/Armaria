namespace Armaria.Server.DataAccess.Data;

// One format of an edition, for the book page's Formats list.
public sealed class EditionFileSummaryData
{
    public long Id { get; set; }
    public FileFormat Format { get; set; }
    public long SizeBytes { get; set; }
    // The file is gone from disk (still listed while Show Missing applies).
    public bool Missing { get; set; }
}

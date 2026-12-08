namespace Armaria.Server.DataAccess.Data;

// A book's place in a series (matched by name within the library).
public sealed class SeriesEntryData
{
    // The series' id when read back (series page links); ignored when writing.
    public long Id { get; set; }
    public string Name { get; set; }
    // Used only when the series is new.
    public string SortName { get; set; }
    public double? Position { get; set; }
}

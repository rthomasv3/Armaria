namespace Armaria.Server.DataAccess.Data;

// One row of a stored file's resource index (EPUB spine item, PDF/CBZ page).
public sealed class StoredFileResourceData
{
    public int ResourceIndex { get; set; }
    public long SizeBytes { get; set; }
    public string EntryName { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    // CBZ: ComicInfo's DoublePage flag.
    public bool DoublePage { get; set; }
}

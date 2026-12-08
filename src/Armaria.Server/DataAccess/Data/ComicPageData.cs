namespace Armaria.Server.DataAccess.Data;

// One page of a CBZ, as the scanner recorded it (stored_file_resource).
public sealed class ComicPageData
{
    // Zero-based, in reading order.
    public int Index { get; set; }
    // The image's path inside the zip, with "/" separators.
    public string EntryName { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    // ComicInfo marks it as a two-page spread.
    public bool DoublePage { get; set; }
}

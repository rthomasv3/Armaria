namespace Armaria.Server.Formats.Models;

// One row of the resource index (stored_file_resource): an EPUB spine item, a PDF or CBZ page.
public sealed class ResourceInfo
{
    public int Index { get; set; }
    // Drives the server's TotalProgression: uncompressed bytes for EPUB, 1 per PDF or CBZ page.
    public long SizeBytes { get; set; }
    // EPUB: the item's path inside the zip (diagnostics); CBZ: the page image's entry.
    public string EntryName { get; set; }
    // CBZ: the page's pixel size, from the image header.
    public int? Width { get; set; }
    public int? Height { get; set; }
    // CBZ: ComicInfo marks the page as a two-page spread.
    public bool DoublePage { get; set; }
}

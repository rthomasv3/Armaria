namespace Armaria.Server.Services.Models;

// Where one page is and what will be sent, found without reading the file, so a
// revalidation that ends in a 304 never opens the zip.
public sealed class ComicPageSource
{
    public string FullPath { get; set; }
    public string EntryName { get; set; }
    // The snapped width to shrink to; null sends the original bytes.
    public int? Width { get; set; }
    // Quoted, ready for the header: the stored file's hash, the page, the width step and
    // "jpeg" for JPEG output.
    public string ETag { get; set; }
    // JPEG instead of WebP, and any original that isn't JPEG, PNG or GIF re-encoded (OPDS
    // page streaming allows only those three).
    public bool Jpeg { get; set; }
    public long EditionId { get; set; }
    public int Index { get; set; }
    public int PageCount { get; set; }
}

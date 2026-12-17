using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// One format of an edition. Download: GET /api/books/v1/{bookId}/files/{id}/download.
[GaldrJsonSerializable]
public sealed class EditionFileResponse
{
    public long Id { get; set; }
    // epub, azw3, mobi, cbz or pdf.
    public string Format { get; set; }
    public long SizeBytes { get; set; }
    // Read a page at a time by the comic reader, its pages at .../files/{id}/pages: a CBZ, or
    // an EPUB in a Comics library.
    public bool ComicPages { get; set; }
    public bool Missing { get; set; }
}

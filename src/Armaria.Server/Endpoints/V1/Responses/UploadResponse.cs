using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// A file being uploaded into a library.
[GaldrJsonSerializable]
public sealed class UploadResponse
{
    public string Id { get; set; }
    public long LibraryId { get; set; }
    public string FileName { get; set; }
    // The whole file's size in bytes, and how many have arrived: the next piece starts there.
    public long Size { get; set; }
    public long Received { get; set; }
    // The most bytes one piece may hold.
    public int PieceSize { get; set; }
}

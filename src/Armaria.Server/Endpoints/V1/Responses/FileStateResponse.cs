using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// One file a device has downloaded, as it stands now (GET /api/files/v1).
[GaldrJsonSerializable]
public sealed class FileStateResponse
{
    public long Id { get; set; }
    public long BookId { get; set; }
    public long EditionId { get; set; }
    // Its current SHA-256 (the download endpoint's ETag, without quotes): a downloaded copy
    // with another one is out of date.
    public string Sha256 { get; set; }
    // Gone from disk, kept for now (cleaned up after 7 days).
    public bool Missing { get; set; }
}

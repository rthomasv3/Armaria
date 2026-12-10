using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

[GaldrJsonSerializable]
public sealed class CheckUploadRequest
{
    public long LibraryId { get; set; }
}

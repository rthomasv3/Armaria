using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// Whether files can be added to a library's folder right now.
[GaldrJsonSerializable]
public sealed class UploadCheckResponse
{
    public bool Writable { get; set; }
    // When it isn't: "read-only", "not-allowed", "full", "missing" or "failed".
    public string Reason { get; set; }
    // The same, in a sentence for the person uploading.
    public string Message { get; set; }
}

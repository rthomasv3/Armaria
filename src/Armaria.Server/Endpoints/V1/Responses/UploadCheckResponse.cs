using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// Whether files can be added to a library's folder right now and, when a book was named,
// to that book.
[GaldrJsonSerializable]
public sealed class UploadCheckResponse
{
    public bool Writable { get; set; }
    // When it isn't: "read-only", "not-allowed", "full", "missing", "empty" or "failed" for
    // the folder; "loose-book" for a book that can't take another file.
    public string Reason { get; set; }
    // The same, in a sentence for the person uploading.
    public string Message { get; set; }
}

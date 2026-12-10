using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

[GaldrJsonSerializable]
public sealed class StartUploadRequest
{
    public long LibraryId { get; set; }
    // The file's own name ("Dune.epub"); its extension says what it is.
    public string FileName { get; set; }
    // The whole file's size in bytes.
    public long Size { get; set; }
}

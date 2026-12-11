using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

[GaldrJsonSerializable]
public sealed class CheckUploadRequest
{
    public long LibraryId { get; set; }
    // "Add a file" on a book: the book the file is meant for.
    public long? BookId { get; set; }
}

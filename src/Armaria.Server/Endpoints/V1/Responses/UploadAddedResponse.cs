using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// An upload that is now in its library.
[GaldrJsonSerializable]
public sealed class UploadAddedResponse
{
    // The book the file is part of: a new one, or the one it joined.
    public long BookId { get; set; }
    public long EditionId { get; set; }
    public string Title { get; set; }
    // Where the file was saved, inside the library's folder.
    public string Path { get; set; }
}

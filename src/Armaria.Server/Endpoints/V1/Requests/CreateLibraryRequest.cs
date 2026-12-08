using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

[GaldrJsonSerializable]
public sealed class CreateLibraryRequest
{
    public string Name { get; set; }
    // Absolute path inside the container, e.g. /library/Books.
    public string RootPath { get; set; }
    // "books" or "comics". Fixed once created.
    public string Type { get; set; }
}

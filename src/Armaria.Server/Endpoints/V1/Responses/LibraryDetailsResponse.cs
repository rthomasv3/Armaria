using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// The admin view of a library: includes the server-side root path the list leaves out.
[GaldrJsonSerializable]
public sealed class LibraryDetailsResponse
{
    public long Id { get; set; }
    public string Name { get; set; }
    // "books" or "comics".
    public string Type { get; set; }
    public string RootPath { get; set; }
    // Unix milliseconds UTC.
    public long CreatedAt { get; set; }
}

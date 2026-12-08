using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

// A library's type can't change, so it isn't here.
[GaldrJsonSerializable]
public sealed class UpdateLibraryRequest
{
    public string Name { get; set; }
    public string RootPath { get; set; }
}

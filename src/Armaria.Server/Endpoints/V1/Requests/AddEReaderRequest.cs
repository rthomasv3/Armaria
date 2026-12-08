using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

// Add e-reader: what to call it ("Kobo", "Moon+ on tablet").
[GaldrJsonSerializable]
public sealed class AddEReaderRequest
{
    public string Name { get; set; }
}

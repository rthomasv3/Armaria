using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

// Replaces an edition's metadata. The name isn't editable: it follows the filename suffix.
// A changed ISBN starts the automatic lookup over.
[GaldrJsonSerializable]
public sealed class UpdateEditionRequest
{
    public string Publisher { get; set; }
    public int? PublishedYear { get; set; }
    public string Isbn { get; set; }
    public string Language { get; set; }
    public int? PageCount { get; set; }
}

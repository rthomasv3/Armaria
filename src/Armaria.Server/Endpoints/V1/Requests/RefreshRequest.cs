using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

[GaldrJsonSerializable]
public sealed class RefreshRequest
{
    // The edition to refresh; may be left out when the book has only one.
    public long? EditionId { get; set; }
    public bool ReplaceCover { get; set; }
}

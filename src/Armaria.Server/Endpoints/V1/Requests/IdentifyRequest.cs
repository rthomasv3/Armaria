using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

[GaldrJsonSerializable]
public sealed class IdentifyRequest
{
    // The edition to apply to; may be left out when the book has only one.
    public long? EditionId { get; set; }
    // A candidate's editionKey ("/books/OL3418158M").
    public string EditionKey { get; set; }
    // Swap the edition's cover for the source's. Without it a cover is only added when
    // the edition has none.
    public bool ReplaceCover { get; set; }
}

using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

[GaldrJsonSerializable]
public sealed class ContributorRequest
{
    public string Name { get; set; }
    // A MARC relator code (aut, ill, trl...); empty = aut.
    public string Role { get; set; }
}

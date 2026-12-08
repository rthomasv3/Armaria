using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class ContributorResponse
{
    // The person: their author page's id.
    public long Id { get; set; }
    public string Name { get; set; }
    public string SortName { get; set; }
    // A MARC relator code: aut, ill, trl...
    public string Role { get; set; }
}

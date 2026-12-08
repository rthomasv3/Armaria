using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class IdentifyCandidatesResponse
{
    // Best first.
    public List<IdentifyCandidateResponse> Candidates { get; set; }
}

using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// GET /api/files/v1?ids=: the asked-for files the user can still see. One left out is gone
// (deleted, or no longer visible).
[GaldrJsonSerializable]
public sealed class ListFilesResponse
{
    public List<FileStateResponse> Files { get; set; }
}

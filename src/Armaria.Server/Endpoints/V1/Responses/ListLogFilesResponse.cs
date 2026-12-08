using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class ListLogFilesResponse
{
    // Newest day first.
    public List<LogFileResponse> Files { get; set; }
}

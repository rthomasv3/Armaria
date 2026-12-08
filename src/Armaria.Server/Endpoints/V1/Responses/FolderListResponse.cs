using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class FolderListResponse
{
    // The folder listed, normalized.
    public string Path { get; set; }
    // Its parent; null at the top.
    public string Parent { get; set; }
    public List<FolderResponse> Folders { get; set; }
}

[GaldrJsonSerializable]
public sealed class FolderResponse
{
    public string Name { get; set; }
    public string Path { get; set; }
}

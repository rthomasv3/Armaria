using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

// A MOBI or AZW3 file's sections as foliate-js splits them: one byte size per section, in
// order. Sent the first time the file is opened.
[GaldrJsonSerializable]
public sealed class SaveResourcesRequest
{
    public List<long> Sizes { get; set; }
}

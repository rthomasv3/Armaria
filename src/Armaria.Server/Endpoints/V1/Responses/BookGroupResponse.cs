using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// One section of a grouped listing. The last group holds the books with no series /
// author / genre: its key is "none" and its id and name are null.
[GaldrJsonSerializable]
public sealed class BookGroupResponse
{
    public string Key { get; set; }
    // The series, author or genre to link to.
    public long? Id { get; set; }
    public string Name { get; set; }
    public int Count { get; set; }
}

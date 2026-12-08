using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// An author page's header. Their books: GET /api/books/v1?authorId=.
[GaldrJsonSerializable]
public sealed class AuthorResponse
{
    public long Id { get; set; }
    public string Name { get; set; }
    // Books the signed-in user can see, in every library.
    public int BookCount { get; set; }
}

using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// The user's bookmarks in one file, in book order.
[GaldrJsonSerializable]
public sealed class ListBookmarksResponse
{
    public List<BookmarkResponse> Bookmarks { get; set; }
}

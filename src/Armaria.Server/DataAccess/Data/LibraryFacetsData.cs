using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// The genres and tags in one library, for the library page's filters, by name.
public sealed class LibraryFacetsData
{
    public List<FacetData> Genres { get; } = new List<FacetData>();
    public List<FacetData> Tags { get; } = new List<FacetData>();
}

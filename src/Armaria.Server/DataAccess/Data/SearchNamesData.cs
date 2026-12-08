using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// Every person and series name library search matches against, by id. Not filtered by
// visibility: search only shows a name through links to books that pass the filter.
public sealed class SearchNamesData
{
    public Dictionary<long, SearchableNameData> People { get; } = new Dictionary<long, SearchableNameData>();
    public Dictionary<long, SearchableNameData> Series { get; } = new Dictionary<long, SearchableNameData>();
}

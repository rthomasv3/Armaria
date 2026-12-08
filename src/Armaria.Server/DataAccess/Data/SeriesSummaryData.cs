using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// A series page's header: counted over the books this user can see in this series or
// a series of the same name in another library.
public sealed class SeriesSummaryData
{
    public long Id { get; set; }
    public string Name { get; set; }
    public int BookCount { get; set; }
    // The people who wrote its books, most books first.
    public List<PersonRefData> Authors { get; } = new List<PersonRefData>();
}

using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

public sealed class BookGroupsData
{
    // Rows across every group (the grid's full length, less the group headers).
    public int Total { get; set; }
    public List<BookGroupData> Groups { get; } = new List<BookGroupData>();
}

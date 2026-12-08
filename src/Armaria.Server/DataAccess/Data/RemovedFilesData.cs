using System.Collections.Generic;

namespace Armaria.Server.DataAccess.Data;

// What a missing-file cleanup removed: how many stored files, and the books they belonged to.
public sealed class RemovedFilesData
{
    public int Count { get; set; }
    public List<long> BookIds { get; } = new List<long>();
}

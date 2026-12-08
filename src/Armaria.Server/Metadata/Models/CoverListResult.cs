using System.Collections.Generic;

namespace Armaria.Server.Metadata.Models;

public sealed class CoverListResult
{
    // The edition's covers first, then its work's, without repeats.
    public List<SourceCover> Covers { get; } = new List<SourceCover>();
    public bool Failed { get; set; }
}

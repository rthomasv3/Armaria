using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Metadata.Models;

namespace Armaria.Server.Services.Models;

// What the cover picker offers for one edition.
public sealed class CoverOptions
{
    public CoverStatus Status { get; set; }
    public string CurrentPublicId { get; set; }
    public CoverSource? CurrentSource { get; set; }
    // One of the edition's files has a cover inside.
    public bool EmbeddedAvailable { get; set; }
    public List<SourceCover> SourceCovers { get; } = new List<SourceCover>();
    // The edition has a key or ISBN to ask with, but the source couldn't be reached.
    public bool SourceUnavailable { get; set; }
}

namespace Armaria.Server.Metadata.Models;

// One record fetched by its key: Match, or neither (the source has no such record), or
// Failed (worth trying again).
public sealed class RecordLookupResult
{
    public MetadataMatch Match { get; set; }
    public bool Failed { get; set; }
}

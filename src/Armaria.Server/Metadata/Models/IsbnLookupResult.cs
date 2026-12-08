using System.Collections.Generic;

namespace Armaria.Server.Metadata.Models;

// The outcome of one batch of ISBN lookups. An ISBN that's in neither collection has no
// record at the source (not_found); a failed one should be retried later.
public sealed class IsbnLookupResult
{
    public Dictionary<string, MetadataMatch> Matches { get; } = new Dictionary<string, MetadataMatch>();

    public HashSet<string> Failed { get; } = new HashSet<string>();
}

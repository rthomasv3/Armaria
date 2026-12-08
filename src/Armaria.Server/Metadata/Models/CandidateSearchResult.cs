using System.Collections.Generic;

namespace Armaria.Server.Metadata.Models;

public sealed class CandidateSearchResult
{
    public List<MetadataCandidate> Candidates { get; } = new List<MetadataCandidate>();
    // The source couldn't be reached or sent something unreadable.
    public bool Failed { get; set; }
}

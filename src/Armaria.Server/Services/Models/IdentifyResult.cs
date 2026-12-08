using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Metadata.Models;

namespace Armaria.Server.Services.Models;

public sealed class IdentifyResult
{
    public IdentifyStatus Status { get; set; }
    // Set when Status is InvalidMetadata.
    public MetadataStatus MetadataStatus { get; set; }
    // The book as the user now sees it, after Identify or Refresh.
    public BookDetailsData Book { get; set; }
    // Search results, best first.
    public List<MetadataCandidate> Candidates { get; } = new List<MetadataCandidate>();
}

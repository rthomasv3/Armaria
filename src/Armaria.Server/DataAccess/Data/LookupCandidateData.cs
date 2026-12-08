namespace Armaria.Server.DataAccess.Data;

// An edition waiting for its automatic lookup.
public sealed class LookupCandidateData
{
    public long EditionId { get; set; }
    public long BookId { get; set; }
    public string Isbn { get; set; }
    // A cover is downloaded only for editions without one (embedded covers win).
    public bool HasCover { get; set; }
}

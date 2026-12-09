namespace Armaria.Server.Updates.Models;

// What a release source answered.
public sealed class ReleaseLookup
{
    public ReleaseLookupStatus Status { get; set; }
    // Found only: the release's version, and the page that describes it.
    public ReleaseVersion Version { get; set; }
    public string Url { get; set; }
    // Failed only: what went wrong, for the log.
    public string Problem { get; set; }
}

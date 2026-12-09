namespace Armaria.Server.Updates.Models;

public enum ReleaseLookupStatus
{
    // There's a newest full release, and it was read.
    Found,
    // There's no full release (none yet, or only pre-releases).
    None,
    // The lookup didn't get an answer it could use; worth trying again soon.
    Failed,
}

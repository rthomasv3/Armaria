using Armaria.Server.Scanning.Models;

namespace Armaria.Server.Scanning;

// Scans run one at a time, in the order asked. Asking for a library that's already
// queued changes nothing; asking for one that's being scanned queues one follow-up scan,
// however many times it's asked meanwhile. force (the Force scan action): the scan takes an
// empty folder as it is; asked for a library that's already queued, that scan is forced.
public interface IScanQueue
{
    void Request(long libraryId, string reason, bool force = false);

    void RequestAll(string reason);

    LibraryScanStatus GetStatus(long libraryId);
}

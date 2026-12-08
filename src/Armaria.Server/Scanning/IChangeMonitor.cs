using Armaria.Server.Scanning.Models;

namespace Armaria.Server.Scanning;

// Told about library changes by the admin endpoints, so watching follows them.
public interface IChangeMonitor
{
    // A library was added, or its root changed: (re)watch it and scan it now.
    void LibraryChanged(long libraryId);

    void LibraryRemoved(long libraryId);

    ChangeDetection GetChangeDetection(long libraryId);
}

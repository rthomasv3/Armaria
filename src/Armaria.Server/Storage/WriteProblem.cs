namespace Armaria.Server.Storage;

// Why a folder couldn't be written to, as far as the system says.
public enum WriteProblem
{
    // Mounted read-only.
    ReadOnly,
    // The server's user isn't allowed to write there.
    NotAllowed,
    // No room left (or over a quota).
    Full,
    // The folder isn't there: a share that's offline or not mounted.
    Missing,
    // The folder is empty although the library has files on record: most likely a share
    // that isn't mounted.
    Empty,
    Other,
}

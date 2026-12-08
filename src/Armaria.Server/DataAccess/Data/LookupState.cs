namespace Armaria.Server.DataAccess.Data;

// An edition's automatic online lookup (edition.lookup_state).
public enum LookupState
{
    // Waiting for the lookup worker.
    Pending,
    // Found and applied (gaps only).
    Matched,
    // The source has no record of the ISBN. Not retried automatically.
    NotFound,
    // A network or source error; retried after the next scan.
    Failed,
    // Nothing to look up.
    NoIsbn,
}

// Minimal APIs treat a non-nullable query-string property as required (Nullable is off,
// so a plain string counts as non-nullable), so this request turns nullable annotations on.
#nullable enable

namespace Armaria.Server.Endpoints.V1.Requests;

// GET /api/libraries/v1/folders?path=... - no path starts at /library (or /).
public sealed class ListFoldersRequest
{
    public string? Path { get; set; }
}

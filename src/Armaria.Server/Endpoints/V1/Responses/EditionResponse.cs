using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

[GaldrJsonSerializable]
public sealed class EditionResponse
{
    public long Id { get; set; }
    public string Name { get; set; }
    // Private to the signed-in user (other users' private editions are never listed).
    // Not "Private": GaldrJson 1.2.2 emits the camelCase name as an unescaped local, and
    // "private" is a C# keyword.
    public bool IsPrivate { get; set; }
    public string Publisher { get; set; }
    public int? PublishedYear { get; set; }
    public string Isbn { get; set; }
    public string Language { get; set; }
    public int? PageCount { get; set; }
    // The 600 px cover (/covers/<id>-600.jpg); null = the placeholder.
    public string CoverUrl { get; set; }
    // The cover's shape (any unit; only the ratio matters); null with no cover.
    public int? CoverWidth { get; set; }
    public int? CoverHeight { get; set; }
    // pending, matched, not-found, failed or no-isbn.
    public string LookupState { get; set; }
    // The Open Library edition it was matched or identified as ("/books/OL3418158M").
    public string OpenLibraryKey { get; set; }
    // Its files, one per format.
    public List<EditionFileResponse> Files { get; set; }
}

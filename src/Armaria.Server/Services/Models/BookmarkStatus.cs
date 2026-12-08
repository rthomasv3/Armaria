namespace Armaria.Server.Services.Models;

public enum BookmarkStatus
{
    Success,
    // No such book, file or bookmark, or none the user can see.
    NotFound,
    // A progression outside 0-1 (or not 0 on a page), or a resource index past the file's end.
    InvalidPosition,
    // An unknown anchor kind, KOReader's, or an anchor that doesn't fit its kind.
    InvalidAnchor,
    // A snippet longer than BookmarkService.MaxSnippet.
    InvalidSnippet,
}

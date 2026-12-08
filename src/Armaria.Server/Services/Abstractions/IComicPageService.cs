using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// Comic pages one at a time, for both the comic reader and OPDS page streaming, so nothing
// here knows about sessions or HTTP. CBZ only; anything else is "not found". Limited to
// what the user can see.
public interface IComicPageService
{
    // The page list and reading direction; null when the file isn't a visible CBZ on disk.
    ComicPagesData ListPages(long bookId, long fileId, UserData user);

    // Page `index` (zero-based), shrunk to `width` snapped up to a step (null = the
    // original). Null when there's no such page. `jpeg`: as JPEG (OPDS page streaming)
    // rather than WebP.
    ComicPageSource FindPage(long bookId, long fileId, int index, int? width, UserData user, bool jpeg = false);

    // The page's bytes; null when the zip no longer has it (changed since the last scan).
    ComicPageImage ReadPage(ComicPageSource page);
}

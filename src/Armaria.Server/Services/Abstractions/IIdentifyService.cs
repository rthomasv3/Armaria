using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// Jellyfin-style Identify and Refresh.
// Search for candidates, then apply one: the title, subtitle, description, genres,
// publisher, year, page count and ISBN are replaced wherever the source has a value;
// authors, series and tags are kept, and only filled when the book has none.
public interface IIdentifyService
{
    // By ISBN when one is given, otherwise by title and optional author.
    Task<IdentifyResult> Search(long bookId, UserData user, string title, string author, string isbn, CancellationToken token);

    // editionId may be null when the user can see only one edition. replaceCover swaps the
    // edition's cover for the source's; without it a cover is only added when there's none.
    Task<IdentifyResult> Identify(long bookId, long? editionId, UserData user, string editionKey, bool replaceCover, CancellationToken token);

    // Re-fetches the record the edition was matched or identified as (or looks up its ISBN)
    // and applies it like Identify.
    Task<IdentifyResult> Refresh(long bookId, long? editionId, UserData user, bool replaceCover, CancellationToken token);
}

using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// Choosing an edition's cover: the one inside its file, one of the metadata source's (the
// edition's own, then other editions of its work), an upload, or none. A new cover's sizes
// are made straight away, so the response already shows it.
public interface ICoverPickerService
{
    Task<CoverOptions> ListOptions(long bookId, long editionId, UserData user, CancellationToken token);

    CoverChangeResult GetEmbedded(long bookId, long editionId, UserData user);

    // source: "embedded" (no coverId) or "openlibrary" with a cover id from ListOptions.
    Task<CoverChangeResult> SetFromSource(long bookId, long editionId, UserData user, string source, string coverId, CancellationToken token);

    CoverChangeResult Upload(long bookId, long editionId, UserData user, byte[] image);

    CoverChangeResult Remove(long bookId, long editionId, UserData user);
}

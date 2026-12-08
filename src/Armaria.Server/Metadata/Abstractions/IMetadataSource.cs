using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.Metadata.Models;

namespace Armaria.Server.Metadata.Abstractions;

// An online metadata source (Open Library in v1). Results are already mapped to our own
// shape, so another source (Google Books, post-v1) can slot in behind the same interface.
public interface IMetadataSource
{
    // The most ISBNs one LookUpIsbns call takes.
    int MaxBatch { get; }

    // Looks up to MaxBatch ISBNs (normalized digits). Each ends up matched, failed (worth
    // retrying later), or in neither: the source has no record of it. Throws
    // OperationCanceledException only when the token is cancelled.
    Task<IsbnLookupResult> LookUpIsbns(IReadOnlyList<string> isbns, CancellationToken token);

    // Identify's search: by ISBN when one is given, otherwise by title and (optionally)
    // author. Up to 10 candidates, best first.
    Task<CandidateSearchResult> Search(string title, string author, string isbn, CancellationToken token);

    // The full record behind a candidate or a remembered key, for Identify and Refresh.
    Task<RecordLookupResult> GetRecord(string editionKey, CancellationToken token);

    // The key in its stored form, or null when it isn't one of this source's edition keys.
    string NormalizeKey(string editionKey);

    // The cover picker's choices for an edition, found by its remembered key or else its
    // ISBN: the edition's covers, then its work's (other editions), at most maxCovers.
    Task<CoverListResult> ListCovers(string editionKey, string isbn, int maxCovers, CancellationToken token);

    // The original-size URL for one of ListCovers' ids; null when it isn't a valid id.
    string CoverUrlFor(string coverId);

    // The original-size image behind a match's CoverUrl.
    Task<CoverDownload> DownloadCover(string coverUrl, CancellationToken token);
}

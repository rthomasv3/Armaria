using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.Metadata.Abstractions;
using Armaria.Server.Metadata.Models;

namespace Armaria.UnitTests.Fakes;

// A metadata source answering from tables: an ISBN is matched when Matches has it, failed
// when it's in Failing (or FailEverything is set), and otherwise not found. Thread-safe,
// because integration tests share it with the background lookup worker. The integration
// test project compiles this same file.
public sealed class FakeMetadataSource : IMetadataSource
{
    private readonly object _lock = new object();

    public Dictionary<string, MetadataMatch> Matches { get; } = new Dictionary<string, MetadataMatch>();
    public HashSet<string> Failing { get; } = new HashSet<string>();
    public bool FailEverything { get; set; }
    public Dictionary<string, CoverDownload> Covers { get; } = new Dictionary<string, CoverDownload>();
    // Every match ISBN gets this when set (for tests that don't know the file's ISBN).
    public MetadataMatch MatchAnything { get; set; }

    // Identify: candidates for any search, records by edition key, and a failure switch.
    public List<MetadataCandidate> Candidates { get; } = new List<MetadataCandidate>();
    public Dictionary<string, MetadataMatch> Records { get; } = new Dictionary<string, MetadataMatch>();
    public List<(string Title, string Author, string Isbn)> Searches { get; } = new List<(string, string, string)>();
    public List<string> RecordRequests { get; } = new List<string>();

    // The cover picker: what ListCovers returns, and what it was asked for.
    public List<SourceCover> SourceCovers { get; } = new List<SourceCover>();
    public List<(string EditionKey, string Isbn)> CoverListRequests { get; } = new List<(string, string)>();

    public int MaxBatch { get; set; } = 50;
    public List<List<string>> Batches { get; } = new List<List<string>>();
    public List<string> CoverRequests { get; } = new List<string>();

    public List<string> RequestedIsbns
    {
        get
        {
            lock (_lock)
            {
                List<string> all = new List<string>();
                foreach (List<string> batch in Batches)
                {
                    all.AddRange(batch);
                }
                return all;
            }
        }
    }

    public Task<IsbnLookupResult> LookUpIsbns(IReadOnlyList<string> isbns, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        IsbnLookupResult result = new IsbnLookupResult();
        lock (_lock)
        {
            Batches.Add(new List<string>(isbns));
            foreach (string isbn in isbns)
            {
                if (FailEverything || Failing.Contains(isbn))
                {
                    result.Failed.Add(isbn);
                }
                else if (Matches.TryGetValue(isbn, out MetadataMatch match))
                {
                    result.Matches[isbn] = match;
                }
                else if (MatchAnything != null)
                {
                    result.Matches[isbn] = MatchAnything;
                }
            }
        }
        return Task.FromResult(result);
    }

    public Task<CandidateSearchResult> Search(string title, string author, string isbn, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        CandidateSearchResult result = new CandidateSearchResult();
        lock (_lock)
        {
            Searches.Add((title, author, isbn));
            result.Failed = FailEverything;
            if (!FailEverything)
            {
                result.Candidates.AddRange(Candidates);
            }
        }
        return Task.FromResult(result);
    }

    public Task<RecordLookupResult> GetRecord(string editionKey, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        RecordLookupResult result = new RecordLookupResult();
        lock (_lock)
        {
            RecordRequests.Add(editionKey);
            result.Failed = FailEverything;
            result.Match = FailEverything ? null : Records.GetValueOrDefault(editionKey);
        }
        return Task.FromResult(result);
    }

    public Task<CoverListResult> ListCovers(string editionKey, string isbn, int maxCovers, CancellationToken token)
    {
        CoverListResult result = new CoverListResult();
        lock (_lock)
        {
            CoverListRequests.Add((editionKey, isbn));
            result.Failed = FailEverything;
            if (!FailEverything)
            {
                result.Covers.AddRange(SourceCovers);
            }
        }
        return Task.FromResult(result);
    }

    public string CoverUrlFor(string coverId)
    {
        return long.TryParse(coverId, out long id) && id > 0 ? $"https://covers.openlibrary.org/b/id/{id}.jpg" : null;
    }

    public string NormalizeKey(string editionKey)
    {
        return editionKey != null && editionKey.StartsWith("/books/OL", System.StringComparison.Ordinal) ? editionKey : null;
    }

    public Task<CoverDownload> DownloadCover(string coverUrl, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        CoverDownload download;
        lock (_lock)
        {
            CoverRequests.Add(coverUrl);
            download = Covers.TryGetValue(coverUrl, out CoverDownload found) ? found : new CoverDownload();
        }
        return Task.FromResult(download);
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats;
using Armaria.Server.Live;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Metadata.Abstractions;
using Armaria.Server.Metadata.Models;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

// Automatic metadata lookups: ISBN
// matches only, filling gaps only, never the title, authors or series. The database is the
// queue (edition.lookup_state), worked through one batch at a time on one thread. A run
// happens at startup and after every scan; each run first retries failed editions. If a
// whole batch fails, the source is probably down: the run stops and the rest wait for the
// next one.
public sealed class LookupWorker : BackgroundService, ILookupQueue
{
    private readonly SemaphoreSlim _wake = new SemaphoreSlim(0);
    private readonly IMetadataSource _source;
    private readonly ILookupRepository _lookups;
    private readonly IImportRepository _imports;
    private readonly ICoverService _covers;
    private readonly ICoverQueue _coverQueue;
    private readonly ServerConfig _config;
    private readonly ILogService _log;
    private readonly TimeProvider _time;
    private readonly ILiveHints _hints;
    private int _due;

    public LookupWorker(IMetadataSource source, ILookupRepository lookups, IImportRepository imports, ICoverService covers,
        ICoverQueue coverQueue, ServerConfig config, ILogService log, TimeProvider time, ILiveHints hints)
    {
        _hints = hints;
        _source = source;
        _lookups = lookups;
        _imports = imports;
        _covers = covers;
        _coverQueue = coverQueue;
        _config = config;
        _log = log;
        _time = time;
    }

    public void Wake()
    {
        if (Interlocked.Exchange(ref _due, 1) == 0)
        {
            _wake.Release();
        }
    }

    // One run: retry failed editions, then look up everything pending. The background loop
    // calls this; tests call it directly.
    public async Task<LookupRunSummary> RunOnce(CancellationToken stopping)
    {
        LookupRunSummary summary = new LookupRunSummary { Retried = _lookups.RetryFailed() };
        Stopwatch watch = Stopwatch.StartNew();
        bool more = true;
        while (more && !stopping.IsCancellationRequested)
        {
            List<LookupCandidateData> batch = _lookups.GetPending(_source.MaxBatch);
            more = batch.Count > 0 && await RunBatch(batch, summary, stopping);
        }

        if (summary.Total > 0)
        {
            _log.Info($"Looked up {summary.Total} editions on Open Library in {watch.Elapsed.TotalSeconds:0.0} s: "
                + $"{summary.Matched} matched, {summary.NotFound} not found, {summary.Failed} failed"
                + (summary.SourceUnavailable ? "; stopped until after the next scan" : "")
                + (stopping.IsCancellationRequested ? "; stopped for shutdown" : ""));
        }
        return summary;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Yield();
            _log.Info(_config.ContactEmail == null
                ? "Metadata lookups: Open Library, anonymous (1 request a second; set ARMARIA_CONTACT_EMAIL for 3)"
                : "Metadata lookups: Open Library, identified by ARMARIA_CONTACT_EMAIL (3 requests a second)");
            Wake();
            while (!stoppingToken.IsCancellationRequested)
            {
                await _wake.WaitAsync(stoppingToken).ConfigureAwait(false);
                Interlocked.Exchange(ref _due, 0);
                try
                {
                    await RunOnce(stoppingToken).ConfigureAwait(false);
                }
                catch (Exception e) when (e is not OperationCanceledException && e is not OutOfMemoryException)
                {
                    _log.Error("A metadata lookup run failed; it's tried again after the next scan.", e);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down; pending editions are looked up after the next start.
        }
    }

    // False when the run should stop: the whole batch failed.
    private async Task<bool> RunBatch(List<LookupCandidateData> batch, LookupRunSummary summary, CancellationToken stopping)
    {
        // Copies of one book share an ISBN; it's asked for once.
        Dictionary<string, List<LookupCandidateData>> byIsbn = new Dictionary<string, List<LookupCandidateData>>();
        List<long> noIsbn = new List<long>();
        foreach (LookupCandidateData candidate in batch)
        {
            string isbn = MetadataText.NormalizeIsbn(candidate.Isbn);
            if (isbn == null)
            {
                noIsbn.Add(candidate.EditionId);
            }
            else
            {
                if (!byIsbn.TryGetValue(isbn, out List<LookupCandidateData> editions))
                {
                    editions = new List<LookupCandidateData>();
                    byIsbn[isbn] = editions;
                }
                editions.Add(candidate);
            }
        }
        _lookups.SetState(noIsbn, LookupState.NoIsbn, Now());

        bool keepGoing = true;
        if (byIsbn.Count > 0)
        {
            IsbnLookupResult result = await _source.LookUpIsbns(new List<string>(byIsbn.Keys), stopping);
            if (result.Matches.Count == 0 && result.Failed.Count == byIsbn.Count)
            {
                List<long> all = new List<long>();
                foreach (LookupCandidateData candidate in batch)
                {
                    all.Add(candidate.EditionId);
                }
                _lookups.SetState(all, LookupState.Failed, Now());
                summary.Failed += all.Count;
                summary.SourceUnavailable = true;
                keepGoing = false;
            }
            else
            {
                await ApplyResults(byIsbn, result, summary, stopping);
            }
        }
        return keepGoing;
    }

    private async Task ApplyResults(Dictionary<string, List<LookupCandidateData>> byIsbn, IsbnLookupResult result,
        LookupRunSummary summary, CancellationToken stopping)
    {
        List<string> existingGenres = _imports.GetGenreNames();
        List<long> notFound = new List<long>();
        List<long> failed = new List<long>();
        foreach (KeyValuePair<string, List<LookupCandidateData>> entry in byIsbn)
        {
            foreach (LookupCandidateData candidate in entry.Value)
            {
                if (result.Matches.TryGetValue(entry.Key, out MetadataMatch match))
                {
                    LookupState state = await Fill(candidate, match, existingGenres, stopping);
                    if (state == LookupState.Matched)
                    {
                        summary.Matched++;
                    }
                    else
                    {
                        summary.Failed++;
                    }
                }
                else if (result.Failed.Contains(entry.Key))
                {
                    failed.Add(candidate.EditionId);
                }
                else
                {
                    notFound.Add(candidate.EditionId);
                }
            }
        }
        _lookups.SetState(notFound, LookupState.NotFound, Now());
        _lookups.SetState(failed, LookupState.Failed, Now());
        summary.NotFound += notFound.Count;
        summary.Failed += failed.Count;
    }

    // A cover download that fails still fills the rest now; the edition is marked failed,
    // so the retry after the next scan fetches the cover (filling gaps twice is harmless).
    private async Task<LookupState> Fill(LookupCandidateData candidate, MetadataMatch match, List<string> existingGenres,
        CancellationToken stopping)
    {
        LookupFillData fill = new LookupFillData
        {
            EditionId = candidate.EditionId,
            OpenLibraryKey = match.EditionKey,
            Description = match.Description,
            Publisher = match.Publisher,
            PublishedYear = match.PublishYear,
            PageCount = match.PageCount,
        };
        SplitGenresAndTags(match, existingGenres, fill);

        LookupState state = LookupState.Matched;
        if (!candidate.HasCover && match.CoverUrl != null)
        {
            CoverDownload download = await _source.DownloadCover(match.CoverUrl, stopping);
            if (download.Failed)
            {
                state = LookupState.Failed;
            }
            else if (download.Bytes != null)
            {
                fill.Cover = StoreCover(download.Bytes, candidate);
            }
        }

        bool filled = _lookups.Fill(fill, state, Now());
        if (filled)
        {
            _hints.BooksUpdated(candidate.BookId);
        }
        if (filled && fill.Cover != null && fill.Cover.Id != 0)
        {
            _coverQueue.Enqueue(fill.Cover);
        }
        _log.Debug($"Lookup for edition {candidate.EditionId} (ISBN {match.Isbn}): {match.EditionKey}{(filled ? "" : ", edition gone")}");
        return state;
    }

    // Source genres go through the alias list (unknown ones are kept, in title case);
    // subjects are genres when they match the list or a stored genre, otherwise tags -
    // the same rule as embedded subjects at import.
    private static void SplitGenresAndTags(MetadataMatch match, List<string> existingGenres, LookupFillData fill)
    {
        foreach (string name in match.Genres)
        {
            AddDistinct(fill.Genres, GenreList.FromSource(name, existingGenres));
        }
        foreach (string subject in match.Subjects)
        {
            string genre = GenreList.Match(subject, existingGenres);
            if (genre != null)
            {
                AddDistinct(fill.Genres, genre);
            }
            else
            {
                AddDistinct(fill.Tags, subject);
            }
        }
    }

    private static void AddDistinct(List<string> list, string value)
    {
        if (!list.Exists(v => string.Equals(v, value, StringComparison.OrdinalIgnoreCase)))
        {
            list.Add(value);
        }
    }

    // An image that can't be decoded just means no cover, as at import.
    private CoverData StoreCover(byte[] image, LookupCandidateData candidate)
    {
        CoverData cover = null;
        try
        {
            cover = _covers.StoreCover(image, CoverSource.Online);
            if (cover == null)
            {
                _log.Warn($"Open Library's cover for edition {candidate.EditionId} couldn't be read; keeping the placeholder.");
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.Warn($"Saving Open Library's cover for edition {candidate.EditionId} failed.", e);
        }
        return cover;
    }

    private long Now()
    {
        return _time.GetUtcNow().ToUnixTimeMilliseconds();
    }
}

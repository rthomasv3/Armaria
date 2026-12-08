using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.Formats;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Metadata.Abstractions;
using Armaria.Server.Metadata.Models;
using Armaria.Server.Metadata.OpenLibrary.Models;

namespace Armaria.Server.Metadata.OpenLibrary;

// Open Library lookups, worked out against the live API. One batch of ISBNs costs:
// 1. one Books API request (jscmd=details) for the edition records, keyed by ISBN;
// 2. one search.json request for those editions' works (subjects, genre names);
// 3. one /works request per book whose edition has no description of its own.
// Every request, covers included, waits its turn on the shared pacer.
public sealed partial class OpenLibrarySource : IMetadataSource
{
    public const string ApiBase = "https://openlibrary.org";
    public const string CoversBase = "https://covers.openlibrary.org";

    // search.json returned HTTP 500 for 200 ISBNs and took 2.4 s for 50 when tried.
    public const int BatchSize = 50;

    // Identify shows the top 10 works, each with its best-matching edition.
    public const int CandidateLimit = 10;
    private const string CandidateFields = "key,title,subtitle,author_name,editions,editions.key,editions.title,editions.subtitle,"
        + "editions.isbn,editions.publisher,editions.publish_year,editions.cover_i";

    private readonly HttpClient _http;
    private readonly RequestPacer _pacer;
    private readonly ILogService _log;
    private readonly string _userAgent;

    public OpenLibrarySource(HttpClient http, RequestPacer pacer, ServerConfig config, ILogService log)
    {
        _http = http;
        _pacer = pacer;
        _log = log;
        // Open Library's identified form: an app name plus a contact. The email is never
        // logged.
        _userAgent = config.ContactEmail == null ? "Armaria" : $"Armaria ({config.ContactEmail})";
    }

    public int MaxBatch => BatchSize;

    // The HttpClient the server uses for Open Library: a 30 s timeout per request and room
    // for a large original cover.
    public static HttpClient CreateHttpClient()
    {
        SocketsHttpHandler handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
        };
        HttpClient http = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(30),
            MaxResponseContentBufferSize = 32 * 1024 * 1024,
        };
        return http;
    }

    public async Task<IsbnLookupResult> LookUpIsbns(IReadOnlyList<string> isbns, CancellationToken token)
    {
        if (isbns.Count > BatchSize)
        {
            throw new ArgumentException($"At most {BatchSize} ISBNs per lookup.", nameof(isbns));
        }

        IsbnLookupResult result = new IsbnLookupResult();
        if (isbns.Count > 0)
        {
            List<string> bibkeys = new List<string>();
            foreach (string isbn in isbns)
            {
                bibkeys.Add("ISBN:" + isbn);
            }
            Fetched fetched = await Fetch(bibkeys, token);
            if (fetched.Failed)
            {
                result.Failed.UnionWith(isbns);
            }
            else
            {
                await AddMatches(isbns, fetched, result, token);
            }
        }
        return result;
    }

    public async Task<RecordLookupResult> GetRecord(string editionKey, CancellationToken token)
    {
        RecordLookupResult result = new RecordLookupResult();
        string key = NormalizeKey(editionKey) ?? throw new ArgumentException($"'{editionKey}' isn't an Open Library edition key.", nameof(editionKey));
        string olid = key.Substring("/books/".Length);
        Fetched fetched = await Fetch(new[] { "OLID:" + olid }, token);
        if (fetched.Failed)
        {
            result.Failed = true;
        }
        else if (fetched.Editions.TryGetValue(olid, out OpenLibraryEdition edition))
        {
            (string description, bool failed) = await Describe(edition, new Dictionary<string, Response>(StringComparer.Ordinal), token);
            if (failed)
            {
                result.Failed = true;
            }
            else
            {
                result.Match = ToMatch(null, edition, description, fetched.Works);
            }
        }
        return result;
    }

    public async Task<CandidateSearchResult> Search(string title, string author, string isbn, CancellationToken token)
    {
        CandidateSearchResult result = new CandidateSearchResult();
        string query = isbn != null
            ? "q=" + Uri.EscapeDataString("isbn:" + isbn)
            : "title=" + Uri.EscapeDataString(title ?? "") + (string.IsNullOrWhiteSpace(author) ? "" : "&author=" + Uri.EscapeDataString(author));
        Response search = await GetText($"{ApiBase}/search.json?{query}&fields={CandidateFields}&limit={CandidateLimit}", token);
        List<OpenLibraryCandidate> found = search.Body == null ? null : Parse(search, OpenLibraryParser.ParseCandidates);
        if (found == null)
        {
            result.Failed = true;
        }
        else
        {
            foreach (OpenLibraryCandidate candidate in found)
            {
                MetadataCandidate item = new MetadataCandidate
                {
                    EditionKey = NormalizeKey(candidate.EditionKey),
                    Title = candidate.Title,
                    Subtitle = candidate.Subtitle,
                    PublishedYear = candidate.PublishYear,
                    Publisher = candidate.Publisher,
                    Isbn = PickIsbn(candidate.Isbns, isbn),
                    CoverPreviewUrl = candidate.CoverId == null ? null : $"{CoversBase}/b/id/{candidate.CoverId}-M.jpg",
                };
                item.Authors.AddRange(candidate.Authors);
                if (item.EditionKey != null)
                {
                    result.Candidates.Add(item);
                }
            }
        }
        return result;
    }

    // One Books API request for the edition (by key, else ISBN), then its work record.
    public async Task<CoverListResult> ListCovers(string editionKey, string isbn, int maxCovers, CancellationToken token)
    {
        CoverListResult result = new CoverListResult();
        string key = NormalizeKey(editionKey);
        string bibkey = key != null ? "OLID:" + key.Substring("/books/".Length) : isbn != null ? "ISBN:" + isbn : null;
        if (bibkey != null)
        {
            Response books = await GetText(BooksUrl(new[] { bibkey }), token);
            Dictionary<string, OpenLibraryEdition> editions = books.Body == null ? null : Parse(books, OpenLibraryParser.ParseBooksDetails);
            OpenLibraryEdition edition = editions?.GetValueOrDefault(bibkey.Substring(bibkey.IndexOf(':') + 1));
            result.Failed = editions == null;
            if (edition != null)
            {
                List<long> ids = new List<long>(edition.CoverIds);
                int fromEdition = ids.Count;
                if (edition.WorkKey != null && ids.Count < maxCovers)
                {
                    Response work = await GetText(ApiBase + edition.WorkKey + ".json", token);
                    List<long> workCovers = work.Body == null ? null : Parse(work, OpenLibraryParser.ParseWorkCovers);
                    // The edition's covers are still worth showing when its work can't be read.
                    foreach (long id in workCovers ?? new List<long>())
                    {
                        if (!ids.Contains(id))
                        {
                            ids.Add(id);
                        }
                    }
                }
                for (int i = 0; i < ids.Count && i < maxCovers; i++)
                {
                    result.Covers.Add(new SourceCover
                    {
                        Id = ids[i].ToString(System.Globalization.CultureInfo.InvariantCulture),
                        FromEdition = i < fromEdition,
                        PreviewUrl = $"{CoversBase}/b/id/{ids[i]}-M.jpg",
                    });
                }
            }
        }
        return result;
    }

    public string CoverUrlFor(string coverId)
    {
        bool valid = long.TryParse(coverId, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long id) && id > 0;
        return valid ? CoverUrl(id) : null;
    }

    // "/books/OL3418158M" or "OL3418158M" -> "/books/OL3418158M"; anything else -> null.
    public string NormalizeKey(string editionKey)
    {
        string key = editionKey?.Trim();
        if (key != null && key.StartsWith("/books/", StringComparison.Ordinal))
        {
            key = key.Substring("/books/".Length);
        }
        return key != null && EditionId().IsMatch(key) ? "/books/" + key : null;
    }

    public async Task<CoverDownload> DownloadCover(string coverUrl, CancellationToken token)
    {
        CoverDownload download = new CoverDownload();
        await _pacer.WaitTurn(token);
        Stopwatch timer = Stopwatch.StartNew();
        try
        {
            using (HttpRequestMessage request = Request(coverUrl))
            using (HttpResponseMessage response = await _http.SendAsync(request, token))
            {
                if (response.StatusCode == HttpStatusCode.OK)
                {
                    download.Bytes = await response.Content.ReadAsByteArrayAsync(token);
                }
                else if (response.StatusCode != HttpStatusCode.NotFound)
                {
                    download.Failed = true;
                    _log.Warn($"Open Library cover {coverUrl} returned HTTP {(int)response.StatusCode}");
                }
                _log.Debug($"Open Library GET {coverUrl} -> {(int)response.StatusCode} in {timer.ElapsedMilliseconds} ms");
            }
        }
        catch (Exception exception) when (IsRequestFailure(exception, token))
        {
            download.Failed = true;
            _log.Warn($"Open Library cover {coverUrl} failed: {exception.Message}");
        }
        return download;
    }

    public static string CoverUrl(long coverId)
    {
        // No size suffix: the original upload. The -L size is capped around 500 px tall.
        return $"{CoversBase}/b/id/{coverId}.jpg";
    }

    private async Task AddMatches(IReadOnlyList<string> isbns, Fetched fetched, IsbnLookupResult result, CancellationToken token)
    {
        // Two editions of one work only fetch its description once.
        Dictionary<string, Response> workRecords = new Dictionary<string, Response>(StringComparer.Ordinal);
        foreach (string isbn in isbns)
        {
            if (fetched.Editions.TryGetValue(isbn, out OpenLibraryEdition edition))
            {
                (string description, bool failed) = await Describe(edition, workRecords, token);
                if (failed)
                {
                    result.Failed.Add(isbn);
                }
                else
                {
                    result.Matches[isbn] = ToMatch(isbn, edition, description, fetched.Works);
                }
            }
        }
    }

    // The edition records for these bibkeys, plus their works' subjects, genres and
    // authors. Failed when either request does.
    private async Task<Fetched> Fetch(IReadOnlyList<string> bibkeys, CancellationToken token)
    {
        Fetched fetched = new Fetched();
        Response books = await GetText(BooksUrl(bibkeys), token);
        fetched.Editions = books.Body == null ? null : Parse(books, OpenLibraryParser.ParseBooksDetails);

        List<string> workKeys = new List<string>();
        if (fetched.Editions != null)
        {
            foreach (OpenLibraryEdition edition in fetched.Editions.Values)
            {
                if (edition.WorkKey != null && !workKeys.Contains(edition.WorkKey))
                {
                    workKeys.Add(edition.WorkKey);
                }
            }
        }

        fetched.Works = new Dictionary<string, OpenLibraryWork>();
        if (workKeys.Count > 0)
        {
            Response search = await GetText(WorkSearchUrl(workKeys), token);
            fetched.Works = search.Body == null ? null : Parse(search, OpenLibraryParser.ParseWorkSearch);
        }
        fetched.Failed = fetched.Editions == null || fetched.Works == null;
        return fetched;
    }

    // The edition's own description, else its work's (one /works request, shared through
    // workRecords). A work that's gone (404) just means no description.
    private async Task<(string Description, bool Failed)> Describe(OpenLibraryEdition edition, Dictionary<string, Response> workRecords,
        CancellationToken token)
    {
        string description = edition.Description;
        bool failed = false;
        if (description == null && edition.WorkKey != null)
        {
            if (!workRecords.TryGetValue(edition.WorkKey, out Response work))
            {
                work = await GetText(ApiBase + edition.WorkKey + ".json", token);
                workRecords[edition.WorkKey] = work;
            }
            if (work.Body != null)
            {
                description = Parse(work, OpenLibraryParser.ParseWorkDescription);
                failed = work.ParseFailed;
            }
            else
            {
                failed = work.Status != HttpStatusCode.NotFound;
            }
        }
        return (description, failed);
    }

    private static MetadataMatch ToMatch(string isbn, OpenLibraryEdition edition, string description,
        Dictionary<string, OpenLibraryWork> works)
    {
        MetadataMatch match = new MetadataMatch
        {
            Isbn = isbn,
            EditionKey = edition.Key,
            Title = edition.Title,
            Subtitle = edition.Subtitle,
            Series = edition.Series,
            WorkKey = edition.WorkKey,
            Description = description,
            Publisher = edition.Publisher,
            PublishYear = edition.PublishYear,
            PageCount = edition.PageCount,
            CoverUrl = edition.CoverId == null ? null : CoverUrl(edition.CoverId.Value),
        };
        foreach (string listed in edition.Isbns)
        {
            string normalized = MetadataText.NormalizeIsbn(listed);
            if (normalized != null && !match.Isbns.Contains(normalized))
            {
                match.Isbns.Add(normalized);
            }
        }
        foreach ((string name, string role) in edition.Contributors)
        {
            string code = OpenLibraryParser.MapRole(role);
            if (code != null)
            {
                match.Contributors.Add(new MetadataContributor { Name = name, Role = code });
            }
        }
        if (edition.WorkKey != null && works.TryGetValue(edition.WorkKey, out OpenLibraryWork work))
        {
            match.Genres.AddRange(work.Genres);
            match.Subjects.AddRange(work.Subjects);
            match.Authors.AddRange(work.Authors);
        }
        return match;
    }

    // The candidate's ISBN to show: the one searched for when the edition lists it, else its
    // first 13-digit ISBN, else its first valid one (search mixes the two forms).
    private static string PickIsbn(List<string> listed, string searched)
    {
        List<string> valid = new List<string>();
        foreach (string candidate in listed)
        {
            string normalized = MetadataText.NormalizeIsbn(candidate);
            if (normalized != null)
            {
                valid.Add(normalized);
            }
        }
        string picked = searched != null && valid.Contains(searched) ? searched : valid.Find(i => i.Length == 13);
        return picked ?? (valid.Count > 0 ? valid[0] : null);
    }

    private static string BooksUrl(IReadOnlyList<string> bibkeys)
    {
        StringBuilder keys = new StringBuilder();
        foreach (string bibkey in bibkeys)
        {
            if (keys.Length > 0)
            {
                keys.Append(',');
            }
            int colon = bibkey.IndexOf(':');
            keys.Append(bibkey, 0, colon + 1).Append(Uri.EscapeDataString(bibkey.Substring(colon + 1)));
        }
        return $"{ApiBase}/api/books?bibkeys={keys}&jscmd=details&format=json";
    }

    private static string WorkSearchUrl(List<string> workKeys)
    {
        string query = "key:(" + string.Join(" OR ", workKeys) + ")";
        return $"{ApiBase}/search.json?q={Uri.EscapeDataString(query)}&fields=key,subject,genre_name,author_name&limit={workKeys.Count}";
    }

    // The parsed value, or default with ParseFailed set when Open Library sent something
    // that isn't the JSON we expect (counted as a failure, so it's retried).
    private T Parse<T>(Response response, Func<string, T> parse)
    {
        T value = default;
        try
        {
            value = parse(response.Body);
        }
        catch (JsonException exception)
        {
            response.ParseFailed = true;
            _log.Warn($"Open Library {response.Url} sent unreadable JSON: {exception.Message}");
        }
        return value;
    }

    // Body is null unless the status was 200 OK.
    private async Task<Response> GetText(string url, CancellationToken token)
    {
        Response result = new Response { Url = url };
        await _pacer.WaitTurn(token);
        Stopwatch timer = Stopwatch.StartNew();
        try
        {
            using (HttpRequestMessage request = Request(url))
            using (HttpResponseMessage response = await _http.SendAsync(request, token))
            {
                result.Status = response.StatusCode;
                if (response.StatusCode == HttpStatusCode.OK)
                {
                    result.Body = await response.Content.ReadAsStringAsync(token);
                }
                else if (response.StatusCode != HttpStatusCode.NotFound)
                {
                    _log.Warn($"Open Library {url} returned HTTP {(int)response.StatusCode}");
                }
                _log.Debug($"Open Library GET {url} -> {(int)response.StatusCode} in {timer.ElapsedMilliseconds} ms");
            }
        }
        catch (Exception exception) when (IsRequestFailure(exception, token))
        {
            _log.Warn($"Open Library {url} failed: {exception.Message}");
        }
        return result;
    }

    private HttpRequestMessage Request(string url)
    {
        HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", _userAgent);
        return request;
    }

    // Network errors and timeouts (a TaskCanceledException while our token is still live)
    // are failures to retry; a cancelled token is the server stopping, and propagates.
    private static bool IsRequestFailure(Exception exception, CancellationToken token)
    {
        return exception is HttpRequestException
            || (exception is TaskCanceledException && !token.IsCancellationRequested);
    }

    [System.Text.RegularExpressions.GeneratedRegex("^OL[0-9]{1,12}M$")]
    private static partial System.Text.RegularExpressions.Regex EditionId();

    private sealed class Fetched
    {
        public Dictionary<string, OpenLibraryEdition> Editions { get; set; }
        public Dictionary<string, OpenLibraryWork> Works { get; set; }
        public bool Failed { get; set; }
    }

    private sealed class Response
    {
        public string Url { get; set; }
        public HttpStatusCode Status { get; set; }
        public string Body { get; set; }
        public bool ParseFailed { get; set; }
    }
}

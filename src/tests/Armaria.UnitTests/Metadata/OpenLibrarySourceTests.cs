using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server;
using Armaria.Server.Logging;
using Armaria.Server.Metadata;
using Armaria.Server.Metadata.Models;
using Armaria.Server.Metadata.OpenLibrary;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Metadata;

public sealed class OpenLibrarySourceTests
{
    private const string Books = "https://openlibrary.org/api/books?";
    private const string Search = "https://openlibrary.org/search.json?";
    private const string ThreeBodyWorkUrl = "https://openlibrary.org/works/OL17267881W.json";
    private const string MissingIsbn = "9798876543219";

    private readonly FakeHttpHandler _http = new FakeHttpHandler();
    private readonly FakeLogService _log = new FakeLogService();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Batch_MatchesKnownIsbns_AndLeavesUnknownOnesOut()
    {
        RouteAll();

        IsbnLookupResult result = await Source().LookUpIsbns(Isbns(), Token);

        Assert.Equal(2, result.Matches.Count);
        Assert.Empty(result.Failed);
        Assert.False(result.Matches.ContainsKey(MissingIsbn));

        MetadataMatch mistborn = result.Matches[OpenLibraryResponses.MistbornIsbn];
        Assert.Equal(OpenLibraryResponses.MistbornIsbn, mistborn.Isbn);
        Assert.Equal("/books/OL3418158M", mistborn.EditionKey);
        Assert.Equal(OpenLibraryResponses.MistbornWork, mistborn.WorkKey);
        Assert.StartsWith("Experiencing an epiphany", mistborn.Description);
        Assert.Equal("Tor", mistborn.Publisher);
        Assert.Equal(2006, mistborn.PublishYear);
        Assert.Equal(541, mistborn.PageCount);
        Assert.Equal("https://covers.openlibrary.org/b/id/15134395.jpg", mistborn.CoverUrl);
        Assert.Equal(new[] { "Adventure", "high fantasy" }, mistborn.Genres);
        Assert.Contains("Magic", mistborn.Subjects);

        MetadataMatch threeBody = result.Matches[OpenLibraryResponses.ThreeBodyIsbn];
        Assert.StartsWith("Cixin Liu's trilogy-opening novel", threeBody.Description);
        Assert.Equal(new[] { "Sci-Fi", "Fantasy" }, threeBody.Genres);
    }

    [Fact]
    public async Task Batch_UsesOneBooksRequest_OneSearch_AndWorksOnlyWhereNeeded()
    {
        RouteAll();

        await Source().LookUpIsbns(Isbns(), Token);

        Assert.Equal(3, _http.Urls.Count);
        Assert.Equal("https://openlibrary.org/api/books?bibkeys=ISBN:9780765311788,ISBN:9780765377067,ISBN:9798876543219&jscmd=details&format=json", _http.Urls[0]);
        Assert.Equal("https://openlibrary.org/search.json?q=key%3A%28%2Fworks%2FOL5738148W%20OR%20%2Fworks%2FOL17267881W%29&fields=key,subject,genre_name,author_name&limit=2", _http.Urls[1]);
        // Mistborn's edition has its own description, so only The Three-Body Problem's work is read.
        Assert.Equal(ThreeBodyWorkUrl, _http.Urls[2]);
    }

    [Fact]
    public async Task Batch_EditionsSharingAWork_FetchItOnce()
    {
        _http.Json(Books, """
            {"ISBN:9780765377067":{"details":{"key":"/books/OL1M","works":[{"key":"/works/OL17267881W"}]}},
             "ISBN:9780765382030":{"details":{"key":"/books/OL2M","works":[{"key":"/works/OL17267881W"}]}}}
            """);
        _http.Json(Search, OpenLibraryResponses.WorkSearch);
        _http.Json(ThreeBodyWorkUrl, OpenLibraryResponses.ThreeBodyWorkRecord);

        IsbnLookupResult result = await Source().LookUpIsbns(new[] { "9780765377067", "9780765382030" }, Token);

        Assert.Equal(2, result.Matches.Count);
        Assert.Equal(1, _http.Urls.Count(url => url == ThreeBodyWorkUrl));
        Assert.EndsWith("limit=1", _http.Urls[1]);
    }

    [Fact]
    public async Task NothingFound_IsNeitherMatchedNorFailed_AndSkipsTheSearch()
    {
        _http.Json(Books, "{}");

        IsbnLookupResult result = await Source().LookUpIsbns(new[] { MissingIsbn }, Token);

        Assert.Empty(result.Matches);
        Assert.Empty(result.Failed);
        Assert.Single(_http.Urls);
    }

    [Fact]
    public async Task EmptyBatch_SendsNothing()
    {
        IsbnLookupResult result = await Source().LookUpIsbns(new string[0], Token);

        Assert.Empty(result.Matches);
        Assert.Empty(_http.Urls);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task BooksRequestFails_WholeBatchFails(HttpStatusCode status)
    {
        _http.Respond(Books, status);

        IsbnLookupResult result = await Source().LookUpIsbns(Isbns(), Token);

        Assert.Empty(result.Matches);
        Assert.Equal(Isbns().ToHashSet(), result.Failed);
    }

    [Fact]
    public async Task SearchFails_WholeBatchFails()
    {
        RouteAll();
        _http.Respond(Search, HttpStatusCode.InternalServerError);

        IsbnLookupResult result = await Source().LookUpIsbns(Isbns(), Token);

        Assert.Empty(result.Matches);
        Assert.Equal(3, result.Failed.Count);
        Assert.Contains(_log.Entries, entry => entry.Severity == LogSeverity.Warn && entry.Message.Contains("HTTP 500"));
    }

    [Fact]
    public async Task UnreadableJson_FailsTheBatch()
    {
        _http.Json(Books, "<!DOCTYPE html><html>Down for maintenance</html>");

        IsbnLookupResult result = await Source().LookUpIsbns(Isbns(), Token);

        Assert.Equal(3, result.Failed.Count);
        Assert.Contains(_log.Entries, entry => entry.Message.Contains("unreadable JSON"));
    }

    [Fact]
    public async Task NetworkError_FailsTheBatch()
    {
        _http.Throw(Books, new HttpRequestException("Name or service not known"));

        IsbnLookupResult result = await Source().LookUpIsbns(Isbns(), Token);

        Assert.Equal(3, result.Failed.Count);
    }

    [Fact]
    public async Task Timeout_FailsTheBatch()
    {
        _http.Throw(Books, new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"));

        IsbnLookupResult result = await Source().LookUpIsbns(Isbns(), Token);

        Assert.Equal(3, result.Failed.Count);
    }

    [Fact]
    public async Task WorkRequestFails_OnlyThatBookFails()
    {
        RouteAll();
        _http.Respond(ThreeBodyWorkUrl, HttpStatusCode.BadGateway);

        IsbnLookupResult result = await Source().LookUpIsbns(Isbns(), Token);

        Assert.True(result.Matches.ContainsKey(OpenLibraryResponses.MistbornIsbn));
        Assert.Equal(new[] { OpenLibraryResponses.ThreeBodyIsbn }, result.Failed);
    }

    [Fact]
    public async Task WorkGone_MatchesWithoutDescription()
    {
        RouteAll();
        _http.Respond(ThreeBodyWorkUrl, HttpStatusCode.NotFound);

        IsbnLookupResult result = await Source().LookUpIsbns(Isbns(), Token);

        Assert.Empty(result.Failed);
        Assert.Null(result.Matches[OpenLibraryResponses.ThreeBodyIsbn].Description);
    }

    [Fact]
    public async Task Cancellation_Propagates()
    {
        RouteAll();
        using (CancellationTokenSource cancel = new CancellationTokenSource())
        {
            cancel.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Source().LookUpIsbns(Isbns(), cancel.Token));
        }
    }

    [Fact]
    public async Task OverBatchSize_Throws()
    {
        string[] isbns = Enumerable.Repeat(OpenLibraryResponses.MistbornIsbn, OpenLibrarySource.BatchSize + 1).ToArray();

        await Assert.ThrowsAsync<ArgumentException>(() => Source().LookUpIsbns(isbns, Token));
    }

    [Fact]
    public async Task UserAgent_Anonymous_OrWithContactEmail()
    {
        RouteAll();
        await Source().LookUpIsbns(Isbns(), Token);
        await Source("admin@example.org").LookUpIsbns(Isbns(), Token);

        Assert.Equal("Armaria", _http.UserAgents[0]);
        Assert.Equal("Armaria (admin@example.org)", _http.UserAgents[^1]);
        Assert.DoesNotContain(_log.Entries, entry => entry.Message.Contains("admin@example.org"));
    }

    [Fact]
    public async Task Cover_Downloaded()
    {
        byte[] image = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 };
        _http.Respond("https://covers.openlibrary.org/b/id/15134395.jpg", HttpStatusCode.OK, image);

        CoverDownload download = await Source().DownloadCover(OpenLibrarySource.CoverUrl(15134395), Token);

        Assert.Equal(image, download.Bytes);
        Assert.False(download.Failed);
    }

    [Fact]
    public async Task Cover_Missing_IsNotAFailure()
    {
        CoverDownload download = await Source().DownloadCover(OpenLibrarySource.CoverUrl(1), Token);

        Assert.Null(download.Bytes);
        Assert.False(download.Failed);
    }

    [Fact]
    public async Task Cover_ServerError_IsAFailure()
    {
        _http.Respond("https://covers.openlibrary.org/", HttpStatusCode.ServiceUnavailable);

        CoverDownload download = await Source().DownloadCover(OpenLibrarySource.CoverUrl(1), Token);

        Assert.Null(download.Bytes);
        Assert.True(download.Failed);
    }

    [Fact]
    public async Task Search_ByTitleAndAuthor_ReturnsCandidates()
    {
        _http.Json(Search, OpenLibraryResponses.CandidateSearch);

        CandidateSearchResult result = await Source().Search("The Way of Kings", "Sanderson", null, Token);

        Assert.False(result.Failed);
        Assert.StartsWith("https://openlibrary.org/search.json?title=The%20Way%20of%20Kings&author=Sanderson&fields=", _http.Urls[0]);
        Assert.EndsWith("&limit=10", _http.Urls[0]);
        Assert.Equal(2, result.Candidates.Count);
        MetadataCandidate first = result.Candidates[0];
        Assert.Equal("/books/OL24383834M", first.EditionKey);
        Assert.Equal("9780765326355", first.Isbn);   // the 13-digit form, though listed second
        Assert.Equal("https://covers.openlibrary.org/b/id/8890435-M.jpg", first.CoverPreviewUrl);
        Assert.Equal(new[] { "Brandon Sanderson" }, first.Authors);
    }

    [Fact]
    public async Task Search_ByIsbn_ShowsThatIsbn()
    {
        _http.Json(Search, OpenLibraryResponses.CandidateSearch);

        CandidateSearchResult result = await Source().Search("ignored", "ignored", "0765326353", Token);

        Assert.StartsWith("https://openlibrary.org/search.json?q=isbn%3A0765326353&fields=", _http.Urls[0]);
        Assert.Equal("0765326353", result.Candidates[0].Isbn);
    }

    [Fact]
    public async Task Search_Fails_WhenOpenLibraryDoes()
    {
        _http.Respond(Search, HttpStatusCode.ServiceUnavailable);

        CandidateSearchResult result = await Source().Search("Dune", null, null, Token);

        Assert.True(result.Failed);
        Assert.Empty(result.Candidates);
    }

    [Fact]
    public async Task GetRecord_FetchesByEditionKey_WithTheIdentifyFields()
    {
        _http.Json(Books, OpenLibraryResponses.RecordByKey);
        _http.Json(Search, OpenLibraryResponses.WorkSearch);

        RecordLookupResult result = await Source().GetRecord("OL3418158M", Token);

        Assert.Equal("https://openlibrary.org/api/books?bibkeys=OLID:OL3418158M&jscmd=details&format=json", _http.Urls[0]);
        Assert.Contains("author_name", _http.Urls[1]);
        Assert.Equal(2, _http.Urls.Count);   // the edition has its own description
        MetadataMatch match = result.Match;
        Assert.Equal("/books/OL3418158M", match.EditionKey);
        Assert.Equal("Mistborn|The Final Empire|The Mistborn Saga #1", $"{match.Title}|{match.Subtitle}|{match.Series}");
        Assert.Equal(new[] { "076531178X" }, match.Isbns);
        Assert.Equal("Kelsier and Vin.", match.Description);
        Assert.Null(match.Isbn);
    }

    [Fact]
    public async Task GetRecord_Unknown_IsNeitherMatchedNorFailed()
    {
        _http.Json(Books, "{}");

        RecordLookupResult result = await Source().GetRecord("/books/OL1M", Token);

        Assert.Null(result.Match);
        Assert.False(result.Failed);
    }

    [Fact]
    public async Task LookUp_MatchesCarryContributorsAndAuthors()
    {
        RouteAll();

        IsbnLookupResult result = await Source().LookUpIsbns(Isbns(), Token);

        MetadataMatch threeBody = result.Matches[OpenLibraryResponses.ThreeBodyIsbn];
        MetadataContributor translator = Assert.Single(threeBody.Contributors);
        Assert.Equal("Ken Liu|trl", $"{translator.Name}|{translator.Role}");
        Assert.Equal(new[] { "9780765377067" }, threeBody.Isbns);
    }

    [Theory]
    [InlineData("/books/OL3418158M", "/books/OL3418158M")]
    [InlineData("OL3418158M", "/books/OL3418158M")]
    [InlineData(" OL1M ", "/books/OL1M")]
    [InlineData("/works/OL5738148W", null)]
    [InlineData("OL3418158W", null)]
    [InlineData("https://evil.example/books/OL1M", null)]
    [InlineData("/books/OL1M/../../x", null)]
    [InlineData(null, null)]
    public void NormalizeKey(string key, string expected)
    {
        Assert.Equal(expected, Source().NormalizeKey(key));
    }

    [Fact]
    public async Task ListCovers_EditionsCoversFirst_ThenTheWorks()
    {
        _http.Json(Books, OpenLibraryResponses.BooksDetails);
        _http.Json(ThreeBodyWorkUrl, """{"covers":[9094212,14000001,14000002]}""");

        CoverListResult result = await Source().ListCovers(null, OpenLibraryResponses.ThreeBodyIsbn, 3, Token);

        Assert.Equal("https://openlibrary.org/api/books?bibkeys=ISBN:9780765377067&jscmd=details&format=json", _http.Urls[0]);
        Assert.Equal(new[] { "9157544|True", "9094212|True", "14000001|False" }, result.Covers.Select(c => $"{c.Id}|{c.FromEdition}"));
        Assert.Equal("https://covers.openlibrary.org/b/id/9157544-M.jpg", result.Covers[0].PreviewUrl);
    }

    [Fact]
    public async Task ListCovers_ByKey_AndWorkUnreadable_StillListsTheEditions()
    {
        _http.Json(Books, OpenLibraryResponses.RecordByKey);
        _http.Respond("https://openlibrary.org/works/", HttpStatusCode.InternalServerError);

        CoverListResult result = await Source().ListCovers("/books/OL3418158M", "9999999999", 20, Token);

        Assert.StartsWith("https://openlibrary.org/api/books?bibkeys=OLID:OL3418158M", _http.Urls[0]);
        Assert.Equal(new[] { "15134395" }, result.Covers.Select(c => c.Id));
        Assert.False(result.Failed);
    }

    [Fact]
    public async Task ListCovers_BooksRequestFails_IsFailed()
    {
        _http.Respond(Books, HttpStatusCode.BadGateway);

        CoverListResult result = await Source().ListCovers("/books/OL1M", null, 20, Token);

        Assert.True(result.Failed);
        Assert.Empty(result.Covers);
    }

    [Theory]
    [InlineData("8890435", "https://covers.openlibrary.org/b/id/8890435.jpg")]
    [InlineData("0", null)]
    [InlineData("-1", null)]
    [InlineData("12a", null)]
    [InlineData("../x", null)]
    [InlineData(null, null)]
    public void CoverUrlFor_OnlyNumericIds(string id, string expected)
    {
        Assert.Equal(expected, Source().CoverUrlFor(id));
    }

    private void RouteAll()
    {
        _http.Json(Books, OpenLibraryResponses.BooksDetails);
        _http.Json(Search, OpenLibraryResponses.WorkSearch);
        _http.Json(ThreeBodyWorkUrl, OpenLibraryResponses.ThreeBodyWorkRecord);
    }

    private static string[] Isbns()
    {
        return new[] { OpenLibraryResponses.MistbornIsbn, OpenLibraryResponses.ThreeBodyIsbn, MissingIsbn };
    }

    private OpenLibrarySource Source(string contactEmail = null)
    {
        ServerConfig config = new ServerConfig { ContactEmail = contactEmail };
        RequestPacer pacer = new RequestPacer(TimeSpan.Zero, TimeProvider.System);
        return new OpenLibrarySource(new HttpClient(_http, disposeHandler: false), pacer, config, _log);
    }
}

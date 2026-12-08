using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Metadata.Models;
using Xunit;

namespace Armaria.IntegrationTests.Metadata;

// Identify and Refresh through the real pipeline, with the fixture's fake metadata source.
public sealed class IdentifyApiTests
{
    private const string Key = "/books/OL3418158M";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Search_Identify_ThenRefresh()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        ImportedIds ids = AddBook(server);
        MetadataCandidate candidate = new MetadataCandidate { EditionKey = Key, Title = "Mistborn", PublishedYear = 2006, Publisher = "Tor", Isbn = "9780765311788" };
        candidate.Authors.Add("Brandon Sanderson");
        server.Metadata.Candidates.Add(candidate);
        MetadataMatch record = new MetadataMatch { EditionKey = Key, Title = "Mistborn", Subtitle = "The Final Empire", Publisher = "Tor" };
        record.Isbns.Add("9780765311788");
        server.Metadata.Records[Key] = record;

        JsonElement search = await GetJson(server.Client, $"/api/books/v1/{ids.BookId}/identify?title=Mistborn&author=Sanderson");
        JsonElement first = search.GetProperty("candidates")[0];
        Assert.Equal("openlibrary|/books/OL3418158M|Mistborn|2006|Brandon Sanderson",
            $"{first.GetProperty("source").GetString()}|{first.GetProperty("editionKey").GetString()}|{first.GetProperty("title").GetString()}|"
            + $"{first.GetProperty("publishedYear").GetInt32()}|{first.GetProperty("authors")[0].GetString()}");

        HttpResponseMessage identified = await server.Client.PostAsJsonAsync($"/api/books/v1/{ids.BookId}/identify",
            new { editionKey = Key, replaceCover = false }, Cancel);
        Assert.Equal(HttpStatusCode.OK, identified.StatusCode);
        JsonElement book = JsonDocument.Parse(await identified.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Equal("Mistborn|The Final Empire", $"{book.GetProperty("title").GetString()}|{book.GetProperty("subtitle").GetString()}");
        JsonElement edition = book.GetProperty("editions")[0];
        Assert.Equal("matched|/books/OL3418158M|9780765311788",
            $"{edition.GetProperty("lookupState").GetString()}|{edition.GetProperty("openLibraryKey").GetString()}|{edition.GetProperty("isbn").GetString()}");

        record.Publisher = "Tor Books";
        HttpResponseMessage refreshed = await server.Client.PostAsJsonAsync($"/api/books/v1/{ids.BookId}/refresh", new { }, Cancel);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.Equal("Tor Books", JsonDocument.Parse(await refreshed.Content.ReadAsStringAsync(Cancel)).RootElement
            .GetProperty("editions")[0].GetProperty("publisher").GetString());
    }

    [Fact]
    public async Task Problems_HaveStableCodes()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        ImportedIds ids = AddBook(server);

        await AssertProblem(server.Client.GetAsync($"/api/books/v1/{ids.BookId}/identify?author=Sanderson", Cancel), HttpStatusCode.BadRequest, "invalid-search");
        await AssertProblem(server.Client.PostAsJsonAsync($"/api/books/v1/{ids.BookId}/identify", new { editionKey = "https://example.org/x" }, Cancel),
            HttpStatusCode.BadRequest, "invalid-edition-key");
        await AssertProblem(server.Client.PostAsJsonAsync($"/api/books/v1/{ids.BookId}/identify", new { editionKey = "/books/OL9M" }, Cancel),
            HttpStatusCode.Conflict, "not-at-source");
        await AssertProblem(server.Client.PostAsJsonAsync($"/api/books/v1/{ids.BookId}/refresh", new { }, Cancel), HttpStatusCode.Conflict, "nothing-to-refresh");
        server.Metadata.FailEverything = true;
        await AssertProblem(server.Client.GetAsync($"/api/books/v1/{ids.BookId}/identify?title=Mistborn", Cancel), HttpStatusCode.BadGateway, "source-unavailable");
        Assert.Equal(HttpStatusCode.NotFound, (await server.Client.GetAsync("/api/books/v1/999/identify?title=Mistborn", Cancel)).StatusCode);
    }

    private static async Task AssertProblem(Task<HttpResponseMessage> request, HttpStatusCode status, string code)
    {
        HttpResponseMessage response = await request;
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement.GetProperty("code").GetString());
    }

    private static ImportedIds AddBook(ServerFixture server)
    {
        long library = new LibraryRepository(server.ConnectionManager).Add(new LibraryData { Name = "Books", RootPath = server.LibraryRoot, Type = LibraryType.Books });
        ImportData data = new ImportData
        {
            Format = FileFormat.Pdf,
            StoredFile = new StoredFileData { LibraryId = library, RelativePath = "mistborn.pdf", Sha256 = "s", KoreaderMd5 = "m", SizeBytes = 1, ModifiedAt = 1 },
            Book = new BookData { Title = "mistborn", SortTitle = "mistborn" },
            Edition = new EditionData { Name = "Standard", LookupState = LookupState.NoIsbn },
        };
        return new ImportRepository(server.ConnectionManager).Import(data);
    }

    private static async Task<JsonElement> GetJson(HttpClient client, string url)
    {
        return JsonDocument.Parse(await client.GetStringAsync(url, Cancel)).RootElement.Clone();
    }
}

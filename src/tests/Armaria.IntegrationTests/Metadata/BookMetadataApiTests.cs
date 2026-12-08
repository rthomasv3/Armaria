using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Xunit;

namespace Armaria.IntegrationTests.Metadata;

// The book detail and edit endpoints through the real pipeline: JSON shapes (GaldrJson
// under the real host), the permission, visibility 404s and problem codes.
public sealed class BookMetadataApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnyUser_CanReadAndEditABookTheyCanSee()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        HttpClient reader = await SignInReaderAsync(server);
        ImportedIds ids = AddBook(server, privateTo: null);

        JsonElement before = await GetJson(reader, $"/api/books/v1/{ids.BookId}");
        Assert.Equal("Way of Kings", before.GetProperty("title").GetString());
        JsonElement edition = before.GetProperty("editions")[0];
        Assert.Equal("pending", edition.GetProperty("lookupState").GetString());
        Assert.False(edition.GetProperty("isPrivate").GetBoolean());
        Assert.Equal("epub", edition.GetProperty("files")[0].GetProperty("format").GetString());

        HttpResponseMessage updated = await reader.PutAsJsonAsync($"/api/books/v1/{ids.BookId}", new
        {
            title = "The Way of Kings",
            description = "Roshar.",
            contributors = new[] { new { name = "Brandon Sanderson", role = "aut" } },
            series = new[] { new { name = "The Stormlight Archive", position = 1.0 } },
            genres = new[] { "Sci-Fi" },
            tags = new[] { "Epic" },
        }, Cancel);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        JsonElement book = JsonDocument.Parse(await updated.Content.ReadAsStringAsync(Cancel)).RootElement;
        Assert.Equal("Way of Kings, The", book.GetProperty("sortTitle").GetString());
        Assert.Equal("Sanderson, Brandon", book.GetProperty("contributors")[0].GetProperty("sortName").GetString());
        Assert.Equal(1.0, book.GetProperty("series")[0].GetProperty("position").GetDouble());
        Assert.Equal("Science Fiction", book.GetProperty("genres")[0].GetString());

        HttpResponseMessage edited = await reader.PutAsJsonAsync($"/api/books/v1/{ids.BookId}/editions/{ids.EditionId}", new
        {
            publisher = "Tor",
            publishedYear = 2010,
            isbn = "9780765326355",
            pageCount = 1008,
        }, Cancel);
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        JsonElement after = JsonDocument.Parse(await edited.Content.ReadAsStringAsync(Cancel)).RootElement.GetProperty("editions")[0];
        Assert.Equal("Tor|2010|9780765326355|1008", $"{after.GetProperty("publisher").GetString()}|{after.GetProperty("publishedYear").GetInt32()}|{after.GetProperty("isbn").GetString()}|{after.GetProperty("pageCount").GetInt32()}");
        Assert.True(after.GetProperty("language").ValueKind == JsonValueKind.Null);
    }

    [Fact]
    public async Task SomeoneElsesPrivateBook_IsNotFound_ForReadsAndEdits()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long adminId = new UserRepository(server.ConnectionManager).GetByUsername(ServerFixture.AdminUsername).Id;
        HttpClient reader = await SignInReaderAsync(server);
        ImportedIds ids = AddBook(server, privateTo: adminId);

        Assert.Equal(HttpStatusCode.NotFound, (await reader.GetAsync($"/api/books/v1/{ids.BookId}", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.PutAsJsonAsync($"/api/books/v1/{ids.BookId}", new { title = "Mine" }, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.PutAsJsonAsync($"/api/books/v1/{ids.BookId}/editions/{ids.EditionId}", new { }, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await server.Client.GetAsync($"/api/books/v1/{ids.BookId}", Cancel)).StatusCode);
        Assert.True((await GetJson(server.Client, $"/api/books/v1/{ids.BookId}")).GetProperty("editions")[0].GetProperty("isPrivate").GetBoolean());
    }

    [Fact]
    public async Task InvalidEdits_AreProblems_WithStableCodes()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        ImportedIds ids = AddBook(server, privateTo: null);

        await AssertProblem(server.Client.PutAsJsonAsync($"/api/books/v1/{ids.BookId}", new { title = "" }, Cancel), "invalid-title");
        await AssertProblem(server.Client.PutAsJsonAsync($"/api/books/v1/{ids.BookId}",
            new { title = "T", contributors = new[] { new { name = "A", role = "writer" } } }, Cancel), "invalid-role");
        await AssertProblem(server.Client.PutAsJsonAsync($"/api/books/v1/{ids.BookId}/editions/{ids.EditionId}", new { isbn = "12345" }, Cancel), "invalid-isbn");
        await AssertProblem(server.Client.PutAsJsonAsync($"/api/books/v1/{ids.BookId}/editions/{ids.EditionId}", new { publishedYear = 99 }, Cancel), "invalid-year");
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.CreateClient().GetAsync($"/api/books/v1/{ids.BookId}", Cancel)).StatusCode);
    }

    private static async Task AssertProblem(Task<HttpResponseMessage> request, string code)
    {
        HttpResponseMessage response = await request;
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement.GetProperty("code").GetString());
    }

    private static ImportedIds AddBook(ServerFixture server, long? privateTo)
    {
        long library = new LibraryRepository(server.ConnectionManager).Add(new LibraryData { Name = "Books", RootPath = server.LibraryRoot, Type = LibraryType.Books });
        ImportData data = new ImportData
        {
            Format = FileFormat.Epub,
            StoredFile = new StoredFileData { LibraryId = library, RelativePath = "a.epub", Sha256 = "s", KoreaderMd5 = "m", SizeBytes = 1, ModifiedAt = 1 },
            Book = new BookData { Title = "Way of Kings", SortTitle = "Way of Kings" },
            Edition = new EditionData { Name = "Standard", PrivateToUserId = privateTo, Isbn = "9780765326355", LookupState = LookupState.Pending },
        };
        return new ImportRepository(server.ConnectionManager).Import(data);
    }

    private static async Task<HttpClient> SignInReaderAsync(ServerFixture server)
    {
        new UserRepository(server.ConnectionManager).Add(new UserData
        {
            Username = "reader",
            PasswordHash = new PasswordHasher(PasswordHasher.DefaultIterations).Hash("reader-password"),
            Role = UserRole.User,
        });
        HttpClient reader = server.CreateClient();
        (await reader.PostAsJsonAsync("/api/sessions/v1",
            new { username = "reader", password = "reader-password", installId = "reader-phone" }, Cancel)).EnsureSuccessStatusCode();
        return reader;
    }

    private static async Task<JsonElement> GetJson(HttpClient client, string url)
    {
        return JsonDocument.Parse(await client.GetStringAsync(url, Cancel)).RootElement.Clone();
    }
}

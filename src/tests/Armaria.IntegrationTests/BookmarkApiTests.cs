using System.IO;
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

namespace Armaria.IntegrationTests;

// The bookmark endpoints through the real host: adding, listing in book order, removing,
// and the error codes the reader switches on.
public sealed class BookmarkApiTests
{
    private const string Cfi = "epubcfi(/6/4!/4/2/1:0)";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AddListAndRemove_ThroughTheApi()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        HttpClient reader = await SignInReader(server);
        ImportedIds book = AddBook(server, AddLibrary(server), "a.epub", null);
        string bookmarks = $"/api/books/v1/{book.BookId}/files/{book.FileId}/bookmarks";

        Assert.Equal(0, (await ReadJson(await reader.GetAsync(bookmarks, Cancel))).GetProperty("bookmarks").GetArrayLength());

        HttpResponseMessage created = await reader.PostAsJsonAsync(bookmarks,
            new { resourceIndex = 1, progression = 0.5, anchorKind = "cfi", anchor = Cfi, snippet = " It is a truth universally acknowledged " }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        JsonElement later = await ReadJson(created);
        long laterId = later.GetProperty("id").GetInt64();
        Assert.Equal($"{bookmarks}/{laterId}", created.Headers.Location.ToString());
        Assert.Equal(200.0 / 300, later.GetProperty("totalProgression").GetDouble(), 6);
        Assert.Equal("cfi", later.GetProperty("anchorKind").GetString());
        Assert.Equal("It is a truth universally acknowledged", later.GetProperty("snippet").GetString());
        Assert.True(later.GetProperty("createdAt").GetInt64() > 0);

        JsonElement earlier = await ReadJson(await reader.PostAsJsonAsync(bookmarks, new { resourceIndex = 0, progression = 0.1, anchorKind = "none" }, Cancel));
        Assert.Equal(JsonValueKind.Null, earlier.GetProperty("snippet").ValueKind);

        JsonElement listed = (await ReadJson(await reader.GetAsync(bookmarks, Cancel))).GetProperty("bookmarks");
        Assert.Equal(new[] { earlier.GetProperty("id").GetInt64(), laterId }, listed.EnumerateArray().Select(b => b.GetProperty("id").GetInt64()));

        Assert.Equal(HttpStatusCode.NoContent, (await reader.DeleteAsync($"{bookmarks}/{laterId}", Cancel)).StatusCode);
        await AssertProblem(await reader.DeleteAsync($"{bookmarks}/{laterId}", Cancel), HttpStatusCode.NotFound, "not-found");
        Assert.Equal(1, (await ReadJson(await reader.GetAsync(bookmarks, Cancel))).GetProperty("bookmarks").GetArrayLength());
    }

    // An add sent again (its answer was lost, or it was queued offline) finds the one stored.
    [Fact]
    public async Task AddingTheSameSpotAgain_Returns200WithTheStoredBookmark()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        HttpClient reader = await SignInReader(server);
        ImportedIds book = AddBook(server, AddLibrary(server), "a.epub", null);
        string bookmarks = $"/api/books/v1/{book.BookId}/files/{book.FileId}/bookmarks";
        object spot = new { resourceIndex = 1, progression = 0.5, anchorKind = "cfi", anchor = Cfi, snippet = "It is a truth" };

        HttpResponseMessage first = await reader.PostAsJsonAsync(bookmarks, spot, Cancel);
        HttpResponseMessage again = await reader.PostAsJsonAsync(bookmarks, spot, Cancel);

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.OK), (first.StatusCode, again.StatusCode));
        Assert.Equal((await ReadJson(first)).GetProperty("id").GetInt64(), (await ReadJson(again)).GetProperty("id").GetInt64());
        Assert.Equal(1, (await ReadJson(await reader.GetAsync(bookmarks, Cancel))).GetProperty("bookmarks").GetArrayLength());
    }

    [Fact]
    public async Task Problems_HaveTheirCodes()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        HttpClient reader = await SignInReader(server);
        long adminId = new UserRepository(server.ConnectionManager).GetByUsername(ServerFixture.AdminUsername).Id;
        long library = AddLibrary(server);
        ImportedIds book = AddBook(server, library, "a.epub", null);
        ImportedIds pdf = AddBook(server, library, "a.pdf", null, FileFormat.Pdf);
        ImportedIds admins = AddBook(server, library, "admins.epub", adminId);
        string bookmarks = $"/api/books/v1/{book.BookId}/files/{book.FileId}/bookmarks";

        await AssertProblem(await reader.PostAsJsonAsync(bookmarks, new { resourceIndex = 5, progression = 0, anchorKind = "none" }, Cancel),
            HttpStatusCode.BadRequest, "invalid-position");
        await AssertProblem(await reader.PostAsJsonAsync(bookmarks, new { resourceIndex = 0, progression = 0, anchorKind = "cfi", anchor = "not a cfi" }, Cancel),
            HttpStatusCode.BadRequest, "invalid-anchor");
        await AssertProblem(await reader.PostAsJsonAsync(bookmarks, new { resourceIndex = 0, progression = 0, anchorKind = "koreader_xpointer", anchor = "/body" }, Cancel),
            HttpStatusCode.BadRequest, "invalid-anchor");
        await AssertProblem(await reader.PostAsJsonAsync(bookmarks,
            new { resourceIndex = 0, progression = 0, anchorKind = "none", snippet = new string('a', BookmarkService.MaxSnippet + 1) }, Cancel),
            HttpStatusCode.BadRequest, "invalid-snippet");
        await AssertProblem(await reader.PostAsJsonAsync($"/api/books/v1/{pdf.BookId}/files/{pdf.FileId}/bookmarks",
            new { resourceIndex = 0, progression = 0.5, anchorKind = "none" }, Cancel),
            HttpStatusCode.BadRequest, "invalid-position");

        // Someone else's private book doesn't exist, as far as this user can tell; nor does a
        // file under a book it isn't in.
        string adminsBookmarks = $"/api/books/v1/{admins.BookId}/files/{admins.FileId}/bookmarks";
        await AssertProblem(await reader.GetAsync(adminsBookmarks, Cancel), HttpStatusCode.NotFound, "not-found");
        await AssertProblem(await reader.PostAsJsonAsync(adminsBookmarks, new { resourceIndex = 0, progression = 0, anchorKind = "none" }, Cancel),
            HttpStatusCode.NotFound, "not-found");
        await AssertProblem(await reader.GetAsync($"/api/books/v1/{book.BookId}/files/{pdf.FileId}/bookmarks", Cancel),
            HttpStatusCode.NotFound, "not-found");

        // Signed out (setup signed server.Client in as the admin): no bookmarks at all.
        using HttpClient signedOut = new HttpClient { BaseAddress = server.Client.BaseAddress };
        Assert.Equal(HttpStatusCode.Unauthorized, (await signedOut.GetAsync(bookmarks, Cancel)).StatusCode);
    }

    private static async Task<HttpClient> SignInReader(ServerFixture server)
    {
        new UserRepository(server.ConnectionManager).Add(new UserData
        {
            Username = "reader",
            PasswordHash = new PasswordHasher(PasswordHasher.DefaultIterations).Hash("reader-password"),
            Role = UserRole.User,
        });
        HttpClient reader = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer() }) { BaseAddress = server.Client.BaseAddress };
        (await reader.PostAsJsonAsync("/api/sessions/v1",
            new { username = "reader", password = "reader-password", installId = "reader-phone", deviceName = "Phone" }, Cancel)).EnsureSuccessStatusCode();
        return reader;
    }

    // Straight into the database: no scan.
    private static long AddLibrary(ServerFixture server)
    {
        return new LibraryRepository(server.ConnectionManager).Add(new LibraryData { Name = "Books", RootPath = Path.Combine(server.LibraryRoot, "Books"), Type = LibraryType.Books });
    }

    // An EPUB has resources of 100 and 200 bytes; a PDF has 4 pages.
    private static ImportedIds AddBook(ServerFixture server, long library, string path, long? privateTo, FileFormat format = FileFormat.Epub)
    {
        ImportData data = new ImportData
        {
            Format = format,
            StoredFile = new StoredFileData { LibraryId = library, RelativePath = path, Sha256 = path, KoreaderMd5 = "m", SizeBytes = 10, ModifiedAt = 1 },
            Book = new BookData { Title = path, SortTitle = path },
            Edition = new EditionData { Name = "Standard", LookupState = LookupState.NoIsbn, PrivateToUserId = privateTo },
        };
        long[] sizes = format == FileFormat.Epub ? new long[] { 100, 200 } : new long[] { 1, 1, 1, 1 };
        for (int i = 0; i < sizes.Length; i++)
        {
            data.Resources.Add(new StoredFileResourceData { ResourceIndex = i, SizeBytes = sizes[i] });
        }
        return new ImportRepository(server.ConnectionManager).Import(data);
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response)
    {
        string body = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        string body = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(response.StatusCode == status, $"{(int)response.StatusCode} {body}");
        Assert.Equal(code, JsonDocument.Parse(body).RootElement.GetProperty("code").GetString());
    }
}

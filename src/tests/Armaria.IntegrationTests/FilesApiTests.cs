using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Xunit;

namespace Armaria.IntegrationTests;

// What a device needs to keep its downloaded books right: checking files against the
// server, and resuming a download by range only while the file is still the same bytes.
public sealed class FilesApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ListFiles_VisibleWithHashAndMissing_OthersLeftOut()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        HttpClient reader = await SignInReader(server);
        long library = AddLibrary(server);
        long adminId = new UserRepository(server.ConnectionManager).GetByUsername(ServerFixture.AdminUsername).Id;
        ImportedIds shared = AddBook(server, library, "shared.epub", null);
        ImportedIds gone = AddBook(server, library, "gone.epub", null);
        ImportedIds admins = AddBook(server, library, "admins.epub", adminId);
        new ScanRepository(server.ConnectionManager).MarkMissing(gone.StoredFileId, 5);

        JsonElement files = (await ReadJson(await reader.GetAsync($"/api/files/v1?ids={shared.FileId},{gone.FileId},{admins.FileId},999", Cancel))).GetProperty("files");

        Assert.Equal(new[] { shared.FileId, gone.FileId }, files.EnumerateArray().Select(f => f.GetProperty("id").GetInt64()).OrderBy(id => id));
        JsonElement first = files.EnumerateArray().Single(f => f.GetProperty("id").GetInt64() == shared.FileId);
        Assert.Equal(shared.BookId, first.GetProperty("bookId").GetInt64());
        Assert.Equal(shared.EditionId, first.GetProperty("editionId").GetInt64());
        Assert.Equal("shared.epub", first.GetProperty("sha256").GetString());
        Assert.False(first.GetProperty("missing").GetBoolean());
        Assert.True(files.EnumerateArray().Single(f => f.GetProperty("id").GetInt64() == gone.FileId).GetProperty("missing").GetBoolean());

        await AssertProblem(await reader.GetAsync("/api/files/v1?ids=1,x", Cancel), HttpStatusCode.BadRequest, "invalid-query");
        await AssertProblem(await reader.GetAsync("/api/files/v1", Cancel), HttpStatusCode.BadRequest, "invalid-query");
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.CreateClient(useCookies: false).GetAsync($"/api/files/v1?ids={shared.FileId}", Cancel)).StatusCode);
    }

    // A paused download asks for the rest with If-Range: the same file gives the rest, a
    // changed one (another hash) gives the whole file again.
    [Fact]
    public async Task Download_ResumesByRange_OnlyWhileTheFileIsTheSame()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = AddLibrary(server);
        ImportedIds book = AddBook(server, library, "a.epub", null);
        Directory.CreateDirectory(Path.Combine(server.LibraryRoot, "Books"));
        byte[] bytes = Encoding.ASCII.GetBytes("0123456789abcdefghij");
        await File.WriteAllBytesAsync(Path.Combine(server.LibraryRoot, "Books", "a.epub"), bytes, Cancel);
        string download = $"/api/books/v1/{book.BookId}/files/{book.FileId}/download";

        HttpResponseMessage rest = await server.Client.SendAsync(Ranged(download, 8, "\"a.epub\""), Cancel);
        HttpResponseMessage changed = await server.Client.SendAsync(Ranged(download, 8, "\"older-hash\""), Cancel);

        Assert.Equal(HttpStatusCode.PartialContent, rest.StatusCode);
        Assert.Equal(bytes.Skip(8).ToArray(), await rest.Content.ReadAsByteArrayAsync(Cancel));
        Assert.Equal(20, rest.Content.Headers.ContentRange.Length);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(bytes, await changed.Content.ReadAsByteArrayAsync(Cancel));
        Assert.Equal("\"a.epub\"", changed.Headers.ETag.Tag);
    }

    private static HttpRequestMessage Ranged(string url, long from, string etag)
    {
        HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Range = new RangeHeaderValue(from, null);
        request.Headers.IfRange = new RangeConditionHeaderValue(new EntityTagHeaderValue(etag));
        return request;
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

    // The path doubles as the hash.
    private static ImportedIds AddBook(ServerFixture server, long library, string path, long? privateTo)
    {
        ImportData data = new ImportData
        {
            Format = FileFormat.Epub,
            StoredFile = new StoredFileData { LibraryId = library, RelativePath = path, Sha256 = path, KoreaderMd5 = "m", SizeBytes = 20, ModifiedAt = 1 },
            Book = new BookData { Title = path, SortTitle = path },
            Edition = new EditionData { Name = "Standard", LookupState = LookupState.NoIsbn, PrivateToUserId = privateTo },
        };
        data.Resources.Add(new StoredFileResourceData { ResourceIndex = 0, SizeBytes = 20 });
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

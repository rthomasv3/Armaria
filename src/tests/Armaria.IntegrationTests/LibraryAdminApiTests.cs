using System;
using System.IO;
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

// Library management through the real pipeline: admin-only writes, real folders on disk.
public sealed class LibraryAdminApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Admin_CreatesReadsUpdatesAndDeletesALibrary()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string books = MakeFolder(server, "library/Books");
        string moved = MakeFolder(server, "nas/Books");

        HttpResponseMessage created = await server.Client.PostAsJsonAsync("/api/libraries/v1",
            new { name = "Books", rootPath = books + "/", type = "books" }, Cancel);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        JsonElement library = await ReadJson(created);
        long id = library.GetProperty("id").GetInt64();
        Assert.Equal($"/api/libraries/v1/{id}", created.Headers.Location?.OriginalString);
        Assert.Equal(books, library.GetProperty("rootPath").GetString());

        string list = await server.Client.GetStringAsync("/api/libraries/v1", Cancel);
        Assert.Contains("\"name\":\"Books\"", list);
        Assert.DoesNotContain("rootPath", list);

        HttpResponseMessage updated = await server.Client.PutAsJsonAsync($"/api/libraries/v1/{id}",
            new { name = "My Books", rootPath = moved }, Cancel);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        JsonElement details = await ReadJson(await server.Client.GetAsync($"/api/libraries/v1/{id}", Cancel));
        Assert.Equal("My Books", details.GetProperty("name").GetString());
        Assert.Equal(moved, details.GetProperty("rootPath").GetString());
        Assert.Equal("books", details.GetProperty("type").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await server.Client.DeleteAsync($"/api/libraries/v1/{id}", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await server.Client.GetAsync($"/api/libraries/v1/{id}", Cancel)).StatusCode);
        Assert.True(Directory.Exists(moved));
    }

    [Fact]
    public async Task Create_MissingFolder_Is400()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();

        HttpResponseMessage response = await server.Client.PostAsJsonAsync("/api/libraries/v1",
            new { name = "Books", rootPath = "/definitely/not/here", type = "books" }, Cancel);

        await AssertProblem(response, HttpStatusCode.BadRequest, "root-not-found");
    }

    [Fact]
    public async Task Create_InsideDataFolder_Is409()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();

        // The fixture's data folder holds the database; the stand-in web root is inside it.
        HttpResponseMessage response = await server.Client.PostAsJsonAsync("/api/libraries/v1",
            new { name = "Books", rootPath = server.WebRoot, type = "books" }, Cancel);

        await AssertProblem(response, HttpStatusCode.Conflict, "root-overlaps");
    }

    [Fact]
    public async Task NonAdmin_CanListButNotManage()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.CreateClient())).EnsureSuccessStatusCode();
        new UserRepository(server.ConnectionManager).Add(new UserData
        {
            Username = "reader",
            PasswordHash = new PasswordHasher(PasswordHasher.DefaultIterations).Hash("reader-password"),
            Role = UserRole.User,
        });
        long libraryId = new LibraryRepository(server.ConnectionManager).Add(
            new LibraryData { Name = "Books", RootPath = MakeFolder(server, "library/Books"), Type = LibraryType.Books });
        HttpClient reader = server.CreateClient();
        HttpResponseMessage signIn = await reader.PostAsJsonAsync("/api/sessions/v1",
            new { username = "reader", password = "reader-password", installId = "reader-phone" }, Cancel);
        Assert.Equal(HttpStatusCode.Created, signIn.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/libraries/v1", Cancel)).StatusCode);
        await AssertProblem(await reader.GetAsync($"/api/libraries/v1/{libraryId}", Cancel), HttpStatusCode.Forbidden, "forbidden");
        await AssertProblem(await reader.PostAsJsonAsync("/api/libraries/v1",
            new { name = "Mine", rootPath = MakeFolder(server, "mine"), type = "books" }, Cancel), HttpStatusCode.Forbidden, "forbidden");
        await AssertProblem(await reader.DeleteAsync($"/api/libraries/v1/{libraryId}", Cancel), HttpStatusCode.Forbidden, "forbidden");
        Assert.NotNull(new LibraryRepository(server.ConnectionManager).Get(libraryId));
    }

    [Fact]
    public async Task SignedOut_Is401NotForbidden()
    {
        using ServerFixture server = new ServerFixture();

        await AssertProblem(await server.Client.PostAsJsonAsync("/api/libraries/v1",
            new { name = "x", rootPath = "/x", type = "books" }, Cancel), HttpStatusCode.Unauthorized, "not-signed-in");
    }

    // Library folders live beside (not inside) the fixture's data folder.
    private static string MakeFolder(ServerFixture server, string relative)
    {
        string path = Path.Combine(server.LibraryRoot, relative);
        Directory.CreateDirectory(path);
        return path;
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response)
    {
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement;
    }

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await ReadJson(response)).GetProperty("code").GetString());
    }
}

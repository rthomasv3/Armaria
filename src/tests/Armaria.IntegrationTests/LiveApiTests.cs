using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Formats;
using Armaria.Server.Services;
using Xunit;

namespace Armaria.IntegrationTests;

// The live-updates books and libraries hints over a real WebSocket, and the book list's
// ids filter that Home's Discover row uses to refresh the cards a hint named.
public sealed class LiveApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task BooksHint_EditsReachEveryone_PrivateEditionsOnlyTheirOwner()
    {
        using ServerFixture server = new ServerFixture();
        (HttpClient admin, CookieContainer adminJar) = Client(server);
        (await server.CompleteSetupAsync(admin)).EnsureSuccessStatusCode();
        (HttpClient reader, CookieContainer readerJar) = await SignInReader(server);
        long adminId = new UserRepository(server.ConnectionManager).GetByUsername(ServerFixture.AdminUsername).Id;
        long library = AddLibrary(server);
        long shared = AddBook(server, library, "shared.epub", "Shared", null);
        long mine = AddBook(server, library, "mine.epub", "Mine", adminId);
        using ClientWebSocket adminSocket = await Connect(server, adminJar);
        using ClientWebSocket readerSocket = await Connect(server, readerJar);

        (await admin.PutAsJsonAsync($"/api/books/v1/{shared}", new { title = "Shared, edited" }, Cancel)).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/api/books/v1/{mine}", new { title = "Mine, edited" }, Cancel)).EnsureSuccessStatusCode();

        HashSet<long> adminHeard = await UpdatedIds(adminSocket, until: ids => ids.Contains(shared) && ids.Contains(mine));
        HashSet<long> readerHeard = await UpdatedIds(readerSocket, until: ids => ids.Contains(shared));

        Assert.Equal(new HashSet<long> { shared, mine }, adminHeard);
        Assert.Equal(new HashSet<long> { shared }, readerHeard);
    }

    [Fact]
    public async Task LibrariesHint_GoesToEveryone()
    {
        using ServerFixture server = new ServerFixture();
        (HttpClient admin, CookieContainer _) = Client(server);
        (await server.CompleteSetupAsync(admin)).EnsureSuccessStatusCode();
        (HttpClient _, CookieContainer readerJar) = await SignInReader(server);
        using ClientWebSocket readerSocket = await Connect(server, readerJar);
        string books = Path.Combine(server.LibraryRoot, "Books");
        Directory.CreateDirectory(books);

        (await admin.PostAsJsonAsync("/api/libraries/v1", new { name = "Books", rootPath = books, type = "books" }, Cancel)).EnsureSuccessStatusCode();

        // The reader isn't an admin, so no scan hints come before it.
        JsonElement hint = JsonDocument.Parse(await Receive(readerSocket, TimeSpan.FromSeconds(15))).RootElement;
        Assert.Equal("libraries", hint.GetProperty("type").GetString());
    }

    [Fact]
    public async Task ListBooks_ByIds_InTheOrderGiven_LeavesOutWhatTheUserCantSee()
    {
        using ServerFixture server = new ServerFixture();
        (HttpClient admin, CookieContainer _) = Client(server);
        (await server.CompleteSetupAsync(admin)).EnsureSuccessStatusCode();
        (HttpClient reader, CookieContainer _) = await SignInReader(server);
        long adminId = new UserRepository(server.ConnectionManager).GetByUsername(ServerFixture.AdminUsername).Id;
        long library = AddLibrary(server);
        long a = AddBook(server, library, "a.epub", "A", null);
        long b = AddBook(server, library, "b.epub", "B", null);
        long mine = AddBook(server, library, "mine.epub", "Mine", adminId);

        JsonElement listed = await ReadJson(await reader.GetAsync($"/api/books/v1?ids={mine},{b},{a}&libraryId=999", Cancel));

        Assert.Equal(new[] { "B", "A" }, listed.GetProperty("books").EnumerateArray().Select(x => x.GetProperty("title").GetString()));
        Assert.Equal(2, listed.GetProperty("total").GetInt32());
        Assert.Equal(new[] { "Mine" }, (await ReadJson(await admin.GetAsync($"/api/books/v1?ids={mine}", Cancel)))
            .GetProperty("books").EnumerateArray().Select(x => x.GetProperty("title").GetString()));

        await AssertProblem(await reader.GetAsync("/api/books/v1?ids=1,x", Cancel), "invalid-query");
        await AssertProblem(await reader.GetAsync("/api/books/v1?ids=-1", Cancel), "invalid-query");
        string tooMany = string.Join(",", Enumerable.Range(1, 501));
        await AssertProblem(await reader.GetAsync($"/api/books/v1?ids={tooMany}", Cancel), "invalid-query");
    }

    // Every updated id heard until `until` holds, or 10 s pass.
    private static async Task<HashSet<long>> UpdatedIds(ClientWebSocket socket, Func<HashSet<long>, bool> until)
    {
        HashSet<long> heard = new HashSet<long>();
        DateTime end = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!until(heard) && DateTime.UtcNow < end)
        {
            JsonElement hint = JsonDocument.Parse(await Receive(socket, end - DateTime.UtcNow)).RootElement;
            if (hint.GetProperty("type").GetString() == "books")
            {
                foreach (JsonElement id in hint.GetProperty("updated").EnumerateArray())
                {
                    heard.Add(id.GetInt64());
                }
            }
        }
        return heard;
    }

    private static (HttpClient Client, CookieContainer Jar) Client(ServerFixture server)
    {
        CookieContainer jar = new CookieContainer();
        HttpClient client = new HttpClient(new HttpClientHandler { CookieContainer = jar }) { BaseAddress = server.Client.BaseAddress };
        return (client, jar);
    }

    private static async Task<(HttpClient, CookieContainer)> SignInReader(ServerFixture server)
    {
        new UserRepository(server.ConnectionManager).Add(new UserData
        {
            Username = "reader",
            PasswordHash = new PasswordHasher(PasswordHasher.DefaultIterations).Hash("reader-password"),
            Role = UserRole.User,
        });
        (HttpClient reader, CookieContainer jar) = Client(server);
        (await reader.PostAsJsonAsync("/api/sessions/v1",
            new { username = "reader", password = "reader-password", installId = "reader-phone" }, Cancel)).EnsureSuccessStatusCode();
        return (reader, jar);
    }

    private static async Task<ClientWebSocket> Connect(ServerFixture server, CookieContainer jar)
    {
        ClientWebSocket socket = new ClientWebSocket();
        socket.Options.Cookies = jar;
        await socket.ConnectAsync(new Uri(new Uri(server.Client.BaseAddress.ToString().Replace("http://", "ws://")), "/api/live/v1"), Cancel);
        return socket;
    }

    private static async Task<string> Receive(ClientWebSocket socket, TimeSpan wait)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(wait > TimeSpan.Zero ? wait : TimeSpan.FromMilliseconds(1));
        byte[] buffer = new byte[8192];
        WebSocketReceiveResult received = await socket.ReceiveAsync(buffer, timeout.Token);
        return Encoding.UTF8.GetString(buffer, 0, received.Count);
    }

    // Straight into the database: no scan, so no scan hints.
    private static long AddLibrary(ServerFixture server)
    {
        return new LibraryRepository(server.ConnectionManager).Add(new LibraryData { Name = "Books", RootPath = Path.Combine(server.LibraryRoot, "Books"), Type = LibraryType.Books });
    }

    private static long AddBook(ServerFixture server, long library, string path, string title, long? privateTo)
    {
        ImportData data = new ImportData
        {
            Format = FileFormat.Epub,
            StoredFile = new StoredFileData { LibraryId = library, RelativePath = path, Sha256 = path, KoreaderMd5 = "m", SizeBytes = 10, ModifiedAt = 1 },
            Book = new BookData { Title = title, SortTitle = title },
            Edition = new EditionData { Name = "Standard", LookupState = LookupState.NoIsbn, PrivateToUserId = privateTo },
        };
        data.Contributors.Add(new ContributorData { Name = "Brandon Sanderson", SortName = "Sanderson, Brandon", Role = "aut" });
        return new ImportRepository(server.ConnectionManager).Import(data).BookId;
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response)
    {
        string body = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static async Task AssertProblem(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement.GetProperty("code").GetString());
    }
}

using System;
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
using Microsoft.Extensions.DependencyInjection;
using Armaria.Server;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Armaria.Server.Updates;
using Xunit;

namespace Armaria.IntegrationTests;

// What Settings uses beyond libraries and logs: About, changing your password, the folder
// browser and the live-updates WebSocket's scan hints.
public sealed class SettingsApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task About_GivesTheVersion()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();

        JsonElement about = await ReadJson(await server.Client.GetAsync("/api/about/v1", Cancel));

        Assert.Equal(ServerVersion.Current, about.GetProperty("version").GetString());
        // <Version> ("1.2.0", or a pre-release's "1.2.0-rc.1"), with "+<commit>" unless it's a
        // release build (Directory.Build.targets).
        Assert.Matches(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?(\+[0-9A-Za-z.-]+)?$", ServerVersion.Current);
    }

    [Fact]
    public async Task Update_TellsAdminsAboutANewerRelease()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        UpdateChecker checker = server.Services.GetRequiredService<UpdateChecker>();

        JsonElement nothing = await ReadJson(await server.Client.GetAsync("/api/about/v1/update", Cancel));
        Assert.Equal(JsonValueKind.Null, nothing.GetProperty("available").ValueKind);

        server.Releases.Publish("99.0.0");
        await checker.CheckOnce(Cancel);
        JsonElement update = await ReadJson(await server.Client.GetAsync("/api/about/v1/update", Cancel));

        Assert.Equal("99.0.0", update.GetProperty("available").GetProperty("version").GetString());
        Assert.Equal("https://github.com/rthomasv3/Armaria/releases/tag/v99.0.0", update.GetProperty("available").GetProperty("url").GetString());
    }

    [Fact]
    public async Task Update_IsForAdminsOnly()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.CreateClient())).EnsureSuccessStatusCode();
        new UserRepository(server.ConnectionManager).Add(new UserData
        {
            Username = "reader",
            PasswordHash = new PasswordHasher(PasswordHasher.DefaultIterations).Hash("reader-password"),
            Role = UserRole.User,
        });
        HttpClient reader = server.CreateClient();
        (await reader.PostAsJsonAsync("/api/sessions/v1",
            new { username = "reader", password = "reader-password", installId = "reader-phone" }, Cancel)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/about/v1/update", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/about/v1", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.CreateClient().GetAsync("/api/about/v1/update", Cancel)).StatusCode);
    }

    [Fact]
    public async Task Notices_GivesTheShippedFile()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.CreateClient().GetAsync("/api/about/v1/notices", Cancel)).StatusCode);

        HttpResponseMessage response = await server.Client.GetAsync("/api/about/v1/notices", Cancel);

        response.EnsureSuccessStatusCode();
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", response.Content.Headers.ContentType?.CharSet);
        string text = await response.Content.ReadAsStringAsync(Cancel);
        Assert.Equal(await File.ReadAllTextAsync(new ServerConfig().NoticesPath, Cancel), text);
        Assert.StartsWith("=====", text);
        Assert.Contains("Armaria - Third-Party Notices", text);
    }

    [Fact]
    public async Task ChangePassword_KeepsThisSession_EndsOthers()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client, "laptop")).EnsureSuccessStatusCode();
        HttpClient phone = server.CreateClient();
        (await server.SignInAsync(phone, installId: "phone")).EnsureSuccessStatusCode();

        await AssertProblem(await server.Client.PutAsJsonAsync("/api/users/v1/current/password",
            new { currentPassword = "wrong-password", newPassword = "brand-new-password" }, Cancel), HttpStatusCode.BadRequest, "wrong-password");
        await AssertProblem(await server.Client.PutAsJsonAsync("/api/users/v1/current/password",
            new { currentPassword = ServerFixture.AdminPassword, newPassword = "short" }, Cancel), HttpStatusCode.BadRequest, "invalid-password");
        Assert.Equal(HttpStatusCode.OK, (await phone.GetAsync("/api/sessions/v1/current", Cancel)).StatusCode);

        HttpResponseMessage changed = await server.Client.PutAsJsonAsync("/api/users/v1/current/password",
            new { currentPassword = ServerFixture.AdminPassword, newPassword = "brand-new-password" }, Cancel);

        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await server.Client.GetAsync("/api/sessions/v1/current", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.GetAsync("/api/sessions/v1/current", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.SignInAsync(server.CreateClient(), installId: "old")).StatusCode);
        Assert.Equal(HttpStatusCode.Created,
            (await server.SignInAsync(server.CreateClient(), "brand-new-password", "new")).StatusCode);
    }

    [Fact]
    public async Task Folders_ListSubfolders_ForAdminsOnly()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        Directory.CreateDirectory(Path.Combine(server.LibraryRoot, "Books"));
        Directory.CreateDirectory(Path.Combine(server.LibraryRoot, "comics"));
        Directory.CreateDirectory(Path.Combine(server.LibraryRoot, ".recycle"));

        JsonElement listing = await ReadJson(await server.Client.GetAsync(
            $"/api/libraries/v1/folders?path={Uri.EscapeDataString(server.LibraryRoot + "/")}", Cancel));

        Assert.Equal(server.LibraryRoot, listing.GetProperty("path").GetString());
        Assert.Equal(server.TempRoot, listing.GetProperty("parent").GetString());
        string[] names = listing.GetProperty("folders").EnumerateArray().Select(f => f.GetProperty("name").GetString()).ToArray();
        Assert.Equal(new[] { "Books", "comics" }, names);
        Assert.Equal(Path.Combine(server.LibraryRoot, "Books"),
            listing.GetProperty("folders")[0].GetProperty("path").GetString());

        await AssertProblem(await server.Client.GetAsync("/api/libraries/v1/folders?path=%2Fdefinitely%2Fnot%2Fhere", Cancel),
            HttpStatusCode.NotFound, "folder-not-found");
        await AssertProblem(await server.Client.GetAsync("/api/libraries/v1/folders?path=relative%2Fpath", Cancel),
            HttpStatusCode.BadRequest, "invalid-path");
        Assert.Equal(HttpStatusCode.OK, (await server.Client.GetAsync("/api/libraries/v1/folders", Cancel)).StatusCode);

        HttpClient reader = await SignInReader(server);
        await AssertProblem(await reader.GetAsync("/api/libraries/v1/folders", Cancel), HttpStatusCode.Forbidden, "forbidden");
    }

    [Fact]
    public async Task LiveSocket_SendsScanHintsToAdmins()
    {
        using ServerFixture server = new ServerFixture();
        CookieContainer jar = new CookieContainer();
        HttpClient admin = new HttpClient(new HttpClientHandler { CookieContainer = jar }) { BaseAddress = server.Client.BaseAddress };
        (await server.CompleteSetupAsync(admin)).EnsureSuccessStatusCode();
        using ClientWebSocket socket = new ClientWebSocket();
        socket.Options.Cookies = jar;
        await socket.ConnectAsync(LiveUri(server), Cancel);

        string books = Path.Combine(server.LibraryRoot, "Books");
        Directory.CreateDirectory(books);
        HttpResponseMessage created = await admin.PostAsJsonAsync("/api/libraries/v1", new { name = "Books", rootPath = books, type = "books" }, Cancel);
        long id = (await ReadJson(created)).GetProperty("id").GetInt64();

        // Adding a library scans it: queued, scanning, then idle, each a hint (beside the
        // libraries hint for the new library).
        int scanHints = 0;
        while (scanHints < 3)
        {
            JsonElement hint = JsonDocument.Parse(await Receive(socket)).RootElement;
            if (hint.GetProperty("type").GetString() == "scan")
            {
                Assert.Equal(id, hint.GetProperty("libraryId").GetInt64());
                scanHints++;
            }
            else
            {
                Assert.Equal("libraries", hint.GetProperty("type").GetString());
            }
        }
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, Cancel);
    }

    [Fact]
    public async Task LiveSocket_NeedsASessionAndAWebSocket()
    {
        using ServerFixture server = new ServerFixture();

        using ClientWebSocket signedOut = new ClientWebSocket();
        await Assert.ThrowsAsync<WebSocketException>(() => signedOut.ConnectAsync(LiveUri(server), Cancel));

        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        await AssertProblem(await server.Client.GetAsync("/api/live/v1", Cancel), HttpStatusCode.BadRequest, "websocket-required");
    }

    private static Uri LiveUri(ServerFixture server)
    {
        return new Uri(new Uri(server.Client.BaseAddress.ToString().Replace("http://", "ws://")), "/api/live/v1");
    }

    private static async Task<string> Receive(ClientWebSocket socket)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        byte[] buffer = new byte[1024];
        WebSocketReceiveResult received = await socket.ReceiveAsync(buffer, timeout.Token);
        return Encoding.UTF8.GetString(buffer, 0, received.Count);
    }

    private static async Task<HttpClient> SignInReader(ServerFixture server)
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

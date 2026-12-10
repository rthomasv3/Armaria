using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Armaria.IntegrationTests;

// Admins managing users (Settings -> Users): the API end to end, the rules that keep an
// admin, and what reaches a changed user's open apps.
public sealed class UsersApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Admin_AddsRenamesPromotesAndDeletesAUser()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();

        HttpResponseMessage added = await server.Client.PostAsJsonAsync("/api/users/v1",
            new { username = " reader ", password = "reader-password", role = "user" }, Cancel);
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        JsonElement user = await ReadJson(added);
        long id = user.GetProperty("id").GetInt64();
        Assert.Equal($"/api/users/v1/{id}", added.Headers.Location?.ToString());
        Assert.Equal("reader", user.GetProperty("username").GetString());
        Assert.Equal("user", user.GetProperty("role").GetString());
        Assert.Equal(JsonValueKind.Null, user.GetProperty("lastActiveAt").ValueKind);

        HttpClient reader = await SignIn(server, "reader", "reader-password");
        JsonElement list = await ReadJson(await server.Client.GetAsync("/api/users/v1", Cancel));
        string[] names = list.GetProperty("users").EnumerateArray().Select(u => u.GetProperty("username").GetString()).ToArray();
        Assert.Equal(new[] { "admin", "reader" }, names);
        Assert.Equal(JsonValueKind.Number, list.GetProperty("users")[1].GetProperty("lastActiveAt").ValueKind);

        HttpResponseMessage updated = await server.Client.PutAsJsonAsync($"/api/users/v1/{id}",
            new { username = "Reader Two", role = "admin" }, Cancel);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        JsonElement current = await ReadJson(await reader.GetAsync("/api/sessions/v1/current", Cancel));
        Assert.Equal("Reader Two", current.GetProperty("user").GetProperty("username").GetString());
        Assert.Equal("admin", current.GetProperty("user").GetProperty("role").GetString());
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/users/v1", Cancel)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await server.Client.DeleteAsync($"/api/users/v1/{id}", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await reader.GetAsync("/api/sessions/v1/current", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await server.Client.GetAsync($"/api/users/v1/{id}", Cancel)).StatusCode);
    }

    // The upload switch: off for a new user, set by an admin, and each session says whether
    // its user may upload (admins always may).
    [Fact]
    public async Task UploadSwitch_IsSetByAnAdmin_AndShowsInTheUsersSession()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long id = await AddUser(server, "reader", "reader-password", "user");
        HttpClient reader = await SignIn(server, "reader", "reader-password");

        Assert.True((await CurrentUser(server.Client)).GetProperty("canUpload").GetBoolean());
        Assert.False((await CurrentUser(reader)).GetProperty("canUpload").GetBoolean());
        Assert.False((await ReadJson(await server.Client.GetAsync($"/api/users/v1/{id}", Cancel))).GetProperty("canUpload").GetBoolean());

        HttpResponseMessage on = await server.Client.PutAsJsonAsync($"/api/users/v1/{id}",
            new { username = "reader", role = "user", canUpload = true }, Cancel);
        Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        Assert.True((await ReadJson(on)).GetProperty("canUpload").GetBoolean());
        Assert.True((await CurrentUser(reader)).GetProperty("canUpload").GetBoolean());

        // Left out of a request, it stays as it is.
        HttpResponseMessage renamed = await server.Client.PutAsJsonAsync($"/api/users/v1/{id}",
            new { username = "Reader", role = "user" }, Cancel);
        Assert.True((await ReadJson(renamed)).GetProperty("canUpload").GetBoolean());

        HttpResponseMessage off = await server.Client.PutAsJsonAsync($"/api/users/v1/{id}",
            new { username = "Reader", role = "user", canUpload = false }, Cancel);
        Assert.False((await ReadJson(off)).GetProperty("canUpload").GetBoolean());
        Assert.False((await CurrentUser(reader)).GetProperty("canUpload").GetBoolean());

        HttpResponseMessage added = await server.Client.PostAsJsonAsync("/api/users/v1",
            new { username = "uploader", password = "uploader-password", role = "user", canUpload = true }, Cancel);
        Assert.True((await ReadJson(added)).GetProperty("canUpload").GetBoolean());
    }

    [Fact]
    public async Task ResetPassword_SignsThemOutEverywhere()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long id = await AddUser(server, "reader", "reader-password", "user");
        HttpClient reader = await SignIn(server, "reader", "reader-password");

        await AssertProblem(await server.Client.PutAsJsonAsync($"/api/users/v1/{id}/password", new { password = "short" }, Cancel),
            HttpStatusCode.BadRequest, "invalid-password");
        HttpResponseMessage reset = await server.Client.PutAsJsonAsync($"/api/users/v1/{id}/password",
            new { password = "brand-new-password" }, Cancel);

        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await reader.GetAsync("/api/sessions/v1/current", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await TrySignIn(server, "reader", "reader-password")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await TrySignIn(server, "reader", "brand-new-password")).StatusCode);
        // The admin who reset it stays signed in.
        Assert.Equal(HttpStatusCode.OK, (await server.Client.GetAsync("/api/sessions/v1/current", Cancel)).StatusCode);
    }

    [Fact]
    public async Task Rules_KeepAnAdmin_AndCheckWhatsSent()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long me = (await ReadJson(await server.Client.GetAsync("/api/sessions/v1/current", Cancel))).GetProperty("user").GetProperty("id").GetInt64();
        long reader = await AddUser(server, "reader", "reader-password", "user");

        await AssertProblem(await server.Client.PostAsJsonAsync("/api/users/v1",
            new { username = "ADMIN", password = "long-enough", role = "user" }, Cancel), HttpStatusCode.Conflict, "username-taken");
        await AssertProblem(await server.Client.PostAsJsonAsync("/api/users/v1",
            new { username = "", password = "long-enough", role = "user" }, Cancel), HttpStatusCode.BadRequest, "invalid-username");
        await AssertProblem(await server.Client.PostAsJsonAsync("/api/users/v1",
            new { username = "ada", password = "long-enough", role = "owner" }, Cancel), HttpStatusCode.BadRequest, "invalid-role");
        await AssertProblem(await server.Client.PutAsJsonAsync($"/api/users/v1/{reader}",
            new { username = "admin", role = "user" }, Cancel), HttpStatusCode.Conflict, "username-taken");

        await AssertProblem(await server.Client.PutAsJsonAsync($"/api/users/v1/{me}",
            new { username = "admin", role = "user" }, Cancel), HttpStatusCode.Conflict, "own-account");
        await AssertProblem(await server.Client.PutAsJsonAsync($"/api/users/v1/{me}/password",
            new { password = "brand-new-password" }, Cancel), HttpStatusCode.Conflict, "own-account");
        await AssertProblem(await server.Client.DeleteAsync($"/api/users/v1/{me}", Cancel), HttpStatusCode.Conflict, "own-account");
        Assert.Equal(HttpStatusCode.OK, (await server.Client.PutAsJsonAsync($"/api/users/v1/{me}",
            new { username = "boss", role = "admin" }, Cancel)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await server.Client.PutAsJsonAsync("/api/users/v1/999",
            new { username = "x", role = "user" }, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await server.Client.DeleteAsync("/api/users/v1/999", Cancel)).StatusCode);
    }

    [Fact]
    public async Task NonAdmins_AreForbidden()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long id = await AddUser(server, "reader", "reader-password", "user");
        HttpClient reader = await SignIn(server, "reader", "reader-password");

        await AssertProblem(await reader.GetAsync("/api/users/v1", Cancel), HttpStatusCode.Forbidden, "forbidden");
        await AssertProblem(await reader.GetAsync($"/api/users/v1/{id}", Cancel), HttpStatusCode.Forbidden, "forbidden");
        await AssertProblem(await reader.PostAsJsonAsync("/api/users/v1",
            new { username = "ada", password = "long-enough", role = "admin" }, Cancel), HttpStatusCode.Forbidden, "forbidden");
        await AssertProblem(await reader.PutAsJsonAsync($"/api/users/v1/{id}", new { username = "reader", role = "admin" }, Cancel),
            HttpStatusCode.Forbidden, "forbidden");
        await AssertProblem(await reader.DeleteAsync($"/api/users/v1/{id}", Cancel), HttpStatusCode.Forbidden, "forbidden");
        // Their own password is still theirs to change.
        Assert.Equal(HttpStatusCode.NoContent, (await reader.PutAsJsonAsync("/api/users/v1/current/password",
            new { currentPassword = "reader-password", newPassword = "brand-new-password" }, Cancel)).StatusCode);
    }

    [Fact]
    public async Task LiveSocket_HearsAboutTheAccount_AndClosesWhenTheUserIsDeleted()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long id = await AddUser(server, "reader", "reader-password", "user");
        CookieContainer jar = new CookieContainer();
        HttpClient reader = new HttpClient(new HttpClientHandler { CookieContainer = jar }) { BaseAddress = server.Client.BaseAddress };
        (await reader.PostAsJsonAsync("/api/sessions/v1",
            new { username = "reader", password = "reader-password", installId = "reader-phone" }, Cancel)).EnsureSuccessStatusCode();
        using ClientWebSocket socket = new ClientWebSocket();
        socket.Options.Cookies = jar;
        await socket.ConnectAsync(new Uri(new Uri(server.Client.BaseAddress.ToString().Replace("http://", "ws://")), "/api/live/v1"), Cancel);

        (await server.Client.PutAsJsonAsync($"/api/users/v1/{id}", new { username = "Reader", role = "user" }, Cancel)).EnsureSuccessStatusCode();
        Assert.Equal("{\"type\":\"account\"}", await Receive(socket));

        (await server.Client.DeleteAsync($"/api/users/v1/{id}", Cancel)).EnsureSuccessStatusCode();
        await Assert.ThrowsAnyAsync<Exception>(() => Receive(socket));
        Assert.NotEqual(WebSocketState.Open, socket.State);
    }

    private static async Task<long> AddUser(ServerFixture server, string username, string password, string role)
    {
        HttpResponseMessage added = await server.Client.PostAsJsonAsync("/api/users/v1", new { username, password, role }, Cancel);
        added.EnsureSuccessStatusCode();
        return (await ReadJson(added)).GetProperty("id").GetInt64();
    }

    private static Task<HttpResponseMessage> TrySignIn(ServerFixture server, string username, string password)
    {
        return server.CreateClient().PostAsJsonAsync("/api/sessions/v1",
            new { username, password, installId = $"try-{Guid.NewGuid():N}" }, Cancel);
    }

    private static async Task<HttpClient> SignIn(ServerFixture server, string username, string password)
    {
        HttpClient client = server.CreateClient();
        (await client.PostAsJsonAsync("/api/sessions/v1", new { username, password, installId = $"{username}-phone" }, Cancel))
            .EnsureSuccessStatusCode();
        return client;
    }

    private static async Task<string> Receive(ClientWebSocket socket)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        byte[] buffer = new byte[1024];
        WebSocketReceiveResult received = await socket.ReceiveAsync(buffer, timeout.Token);
        if (received.MessageType == WebSocketMessageType.Close)
        {
            throw new WebSocketException("Closed");
        }
        return Encoding.UTF8.GetString(buffer, 0, received.Count);
    }

    private static async Task<JsonElement> CurrentUser(HttpClient client)
    {
        JsonElement session = await ReadJson(await client.GetAsync("/api/sessions/v1/current", Cancel));
        return session.GetProperty("user");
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

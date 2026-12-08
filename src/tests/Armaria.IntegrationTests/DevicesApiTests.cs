using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Xunit;

namespace Armaria.IntegrationTests;

// Settings -> Devices end to end: your own devices only, renaming that survives signing in
// again, and removing one signing it out (this one included).
public sealed class DevicesApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_ThisDeviceFirst_SignedOutOnesStay()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client, "laptop")).EnsureSuccessStatusCode();
        HttpClient phone = server.CreateClient();
        (await server.SignInAsync(phone, installId: "phone")).EnsureSuccessStatusCode();
        HttpClient tablet = server.CreateClient();
        (await server.SignInAsync(tablet, installId: "tablet")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NoContent, (await tablet.DeleteAsync("/api/sessions/v1/current", Cancel)).StatusCode);

        JsonElement[] devices = (await ReadJson(await phone.GetAsync("/api/devices/v1", Cancel)))
            .GetProperty("devices").EnumerateArray().ToArray();

        Assert.Equal(3, devices.Length);
        Assert.True(devices[0].GetProperty("current").GetBoolean());
        Assert.True(devices[0].GetProperty("signedIn").GetBoolean());
        Assert.Equal("app", devices[0].GetProperty("type").GetString());
        Assert.Single(devices, d => !d.GetProperty("signedIn").GetBoolean());
        Assert.Single(devices, d => d.GetProperty("current").GetBoolean());
    }

    [Fact]
    public async Task Rename_KeepsTheName_WhenItSignsInAgain()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client, "laptop")).EnsureSuccessStatusCode();
        long id = (await ReadJson(await server.Client.GetAsync("/api/sessions/v1/current", Cancel))).GetProperty("device").GetProperty("id").GetInt64();

        await AssertProblem(await server.Client.PutAsJsonAsync($"/api/devices/v1/{id}", new { name = "  " }, Cancel),
            HttpStatusCode.BadRequest, "invalid-device-name");
        Assert.Equal(HttpStatusCode.NoContent,
            (await server.Client.PutAsJsonAsync($"/api/devices/v1/{id}", new { name = " Desk " }, Cancel)).StatusCode);
        (await server.Client.DeleteAsync("/api/sessions/v1/current", Cancel)).EnsureSuccessStatusCode();
        (await server.SignInAsync(server.Client, installId: "laptop")).EnsureSuccessStatusCode();

        JsonElement session = await ReadJson(await server.Client.GetAsync("/api/sessions/v1/current", Cancel));
        Assert.Equal(id, session.GetProperty("device").GetProperty("id").GetInt64());
        Assert.Equal("Desk", session.GetProperty("device").GetProperty("name").GetString());
    }

    [Fact]
    public async Task Remove_SignsThatDeviceOut()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client, "laptop")).EnsureSuccessStatusCode();
        HttpClient phone = server.CreateClient();
        (await server.SignInAsync(phone, installId: "phone")).EnsureSuccessStatusCode();
        long phoneId = (await ReadJson(await phone.GetAsync("/api/sessions/v1/current", Cancel))).GetProperty("device").GetProperty("id").GetInt64();

        Assert.Equal(HttpStatusCode.NoContent, (await server.Client.DeleteAsync($"/api/devices/v1/{phoneId}", Cancel)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.GetAsync("/api/sessions/v1/current", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await server.Client.GetAsync("/api/sessions/v1/current", Cancel)).StatusCode);
        JsonElement devices = await ReadJson(await server.Client.GetAsync("/api/devices/v1", Cancel));
        Assert.Equal(1, devices.GetProperty("devices").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await server.Client.DeleteAsync($"/api/devices/v1/{phoneId}", Cancel)).StatusCode);
    }

    [Fact]
    public async Task RemoveThisDevice_SignsYouOut()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client, "laptop")).EnsureSuccessStatusCode();
        long id = (await ReadJson(await server.Client.GetAsync("/api/sessions/v1/current", Cancel))).GetProperty("device").GetProperty("id").GetInt64();

        HttpResponseMessage removed = await server.Client.DeleteAsync($"/api/devices/v1/{id}", Cancel);

        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Contains(removed.Headers.GetValues("Set-Cookie"), c => c.StartsWith("armaria_session=;", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.Client.GetAsync("/api/sessions/v1/current", Cancel)).StatusCode);
    }

    [Fact]
    public async Task AnotherUsersDevice_IsNotFound()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client, "laptop")).EnsureSuccessStatusCode();
        long adminDevice = (await ReadJson(await server.Client.GetAsync("/api/sessions/v1/current", Cancel))).GetProperty("device").GetProperty("id").GetInt64();
        new UserRepository(server.ConnectionManager).Add(new UserData
        {
            Username = "reader",
            PasswordHash = new PasswordHasher(PasswordHasher.DefaultIterations).Hash("reader-password"),
            Role = UserRole.User,
        });
        HttpClient reader = server.CreateClient();
        (await reader.PostAsJsonAsync("/api/sessions/v1",
            new { username = "reader", password = "reader-password", installId = "reader-phone" }, Cancel)).EnsureSuccessStatusCode();

        Assert.Equal(1, (await ReadJson(await reader.GetAsync("/api/devices/v1", Cancel))).GetProperty("devices").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await reader.PutAsJsonAsync($"/api/devices/v1/{adminDevice}", new { name = "Mine" }, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.DeleteAsync($"/api/devices/v1/{adminDevice}", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await server.Client.GetAsync("/api/sessions/v1/current", Cancel)).StatusCode);
    }

    [Fact]
    public async Task LiveSocket_ClosesWhenItsDeviceIsRemoved()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client, "laptop")).EnsureSuccessStatusCode();
        CookieContainer jar = new CookieContainer();
        HttpClient phone = new HttpClient(new HttpClientHandler { CookieContainer = jar }) { BaseAddress = server.Client.BaseAddress };
        (await server.SignInAsync(phone, installId: "phone")).EnsureSuccessStatusCode();
        long phoneId = (await ReadJson(await phone.GetAsync("/api/sessions/v1/current", Cancel))).GetProperty("device").GetProperty("id").GetInt64();
        using ClientWebSocket socket = new ClientWebSocket();
        socket.Options.Cookies = jar;
        await socket.ConnectAsync(new Uri(new Uri(server.Client.BaseAddress.ToString().Replace("http://", "ws://")), "/api/live/v1"), Cancel);

        (await server.Client.DeleteAsync($"/api/devices/v1/{phoneId}", Cancel)).EnsureSuccessStatusCode();

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        await Assert.ThrowsAnyAsync<WebSocketException>(async () =>
        {
            WebSocketReceiveResult received = await socket.ReceiveAsync(new byte[256], timeout.Token);
            if (received.MessageType == WebSocketMessageType.Close)
            {
                throw new WebSocketException("Closed");
            }
        });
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

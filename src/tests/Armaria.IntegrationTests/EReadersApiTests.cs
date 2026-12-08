using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Armaria.Server.Services;
using Armaria.Server.Services.Abstractions;
using Xunit;

namespace Armaria.IntegrationTests;

// E-readers and their device passwords end to end: adding
// one in Settings -> Devices, signing in to KOReader sync with it, a new password, removing
// it, renaming the user, and keeping device passwords and app sessions apart.
public sealed class EReadersApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AddAnEReader_ThenKOReaderSignsInWithItsPassword()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();

        HttpResponseMessage added = await server.Client.PostAsJsonAsync("/api/devices/v1/ereaders", new { name = " Kobo " }, Cancel);
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        JsonElement body = await ReadJson(added);
        string password = body.GetProperty("password").GetString();
        Assert.Matches("^[a-z]+ [a-z]+ [a-z]+ [a-z]+$", password);
        Assert.Equal(("Kobo", "ereader"), (body.GetProperty("device").GetProperty("name").GetString(), body.GetProperty("device").GetProperty("type").GetString()));

        HttpResponseMessage auth = await KoAuth(server, ServerFixture.AdminUsername.ToUpperInvariant(), password);
        Assert.Equal(HttpStatusCode.OK, auth.StatusCode);
        Assert.Equal("OK", (await ReadJson(auth)).GetProperty("authorized").GetString());

        JsonElement listed = (await ReadJson(await server.Client.GetAsync("/api/devices/v1", Cancel))).GetProperty("devices")
            .EnumerateArray().Single(d => d.GetProperty("type").GetString() == "ereader");
        Assert.True(listed.GetProperty("signedIn").GetBoolean());
        Assert.True(listed.GetProperty("lastUsedAt").GetInt64() > 0);
    }

    [Fact]
    public async Task WrongPasswords_AreRefusedWithAMessage_AndAppSessionsDontCount()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        Fast(server);
        string password = await AddEReader(server, "Kobo");

        HttpResponseMessage wrong = await KoAuth(server, ServerFixture.AdminUsername, "some other words");
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.StartsWith("Unknown username or wrong device password", (await ReadJson(wrong, false)).GetProperty("message").GetString());

        // The account password isn't a device password, and the signed-in app's cookie opens nothing.
        Assert.Equal(HttpStatusCode.Unauthorized, (await KoAuth(server, ServerFixture.AdminUsername, ServerFixture.AdminPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.Client.GetAsync("/kosync/users/auth", Cancel)).StatusCode);

        // A device password never opens the app API.
        HttpClient device = server.CreateClient(useCookies: false);
        device.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ServerFixture.AdminUsername}:{password}")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await device.GetAsync("/api/devices/v1", Cancel)).StatusCode);

        // Unknown device protocol paths are a plain 404.
        Assert.Equal(HttpStatusCode.NotFound, (await server.CreateClient().GetAsync("/kosync/nothing", Cancel)).StatusCode);
    }

    [Fact]
    public async Task TenFailures_LockTheAddressOut()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        Fast(server);
        string password = await AddEReader(server, "Kobo");

        for (int i = 0; i < DeviceSignInService.LockoutAfter; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await KoAuth(server, ServerFixture.AdminUsername, $"guess {i}")).StatusCode);
        }
        HttpResponseMessage locked = await KoAuth(server, ServerFixture.AdminUsername, password);

        Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);
        Assert.StartsWith("Too many failed sign-ins", (await ReadJson(locked, false)).GetProperty("message").GetString());
    }

    [Fact]
    public async Task BehindAProxy_OnlyTheGuessingVisitorIsLockedOut()
    {
        // Every request comes from the proxy (here 127.0.0.1); its X-Forwarded-For names the
        // visitor.
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        Fast(server);
        string password = await AddEReader(server, "Kobo");

        for (int i = 0; i < DeviceSignInService.LockoutAfter; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await KoAuth(server, ServerFixture.AdminUsername, $"guess {i}", "198.51.100.9")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await KoAuth(server, ServerFixture.AdminUsername, password, "198.51.100.9")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await KoAuth(server, ServerFixture.AdminUsername, password, "203.0.113.7")).StatusCode);
    }

    [Fact]
    public async Task NewPassword_Remove_AndRenamingTheUser_StopTheOldSignIn()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        Fast(server);
        HttpResponseMessage added = await server.Client.PostAsJsonAsync("/api/devices/v1/ereaders", new { name = "Kobo" }, Cancel);
        JsonElement body = await ReadJson(added);
        long id = body.GetProperty("device").GetProperty("id").GetInt64();
        string old = body.GetProperty("password").GetString();
        Assert.Equal(HttpStatusCode.OK, (await KoAuth(server, ServerFixture.AdminUsername, old)).StatusCode);

        // New password: the old one stops at once (it was remembered), the new one works.
        string fresh = (await ReadJson(await server.Client.PostAsync($"/api/devices/v1/{id}/password", null, Cancel))).GetProperty("password").GetString();
        Assert.Equal(HttpStatusCode.Unauthorized, (await KoAuth(server, ServerFixture.AdminUsername, old)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await KoAuth(server, ServerFixture.AdminUsername, fresh)).StatusCode);

        // An app can't have one.
        long app = (await ReadJson(await server.Client.GetAsync("/api/sessions/v1/current", Cancel))).GetProperty("device").GetProperty("id").GetInt64();
        await AssertProblem(await server.Client.PostAsync($"/api/devices/v1/{app}/password", null, Cancel), HttpStatusCode.BadRequest, "not-an-ereader");

        // Renaming the user: the e-reader has to use the new name.
        HttpClient other = await SecondAdmin(server);
        long adminId = (await ReadJson(await server.Client.GetAsync("/api/sessions/v1/current", Cancel))).GetProperty("user").GetProperty("id").GetInt64();
        JsonElement user = await ReadJson(await other.GetAsync($"/api/users/v1/{adminId}", Cancel));
        Assert.Equal(1, user.GetProperty("eReaders").GetInt32());
        (await other.PutAsJsonAsync($"/api/users/v1/{adminId}", new { username = "renamed", role = "admin" }, Cancel)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await KoAuth(server, ServerFixture.AdminUsername, fresh)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await KoAuth(server, "renamed", fresh)).StatusCode);

        // Removed: nothing works.
        Assert.Equal(HttpStatusCode.NoContent, (await server.Client.DeleteAsync($"/api/devices/v1/{id}", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await KoAuth(server, "renamed", fresh)).StatusCode);
    }

    [Fact]
    public async Task AddEReader_NeedsAName()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();

        await AssertProblem(await server.Client.PostAsJsonAsync("/api/devices/v1/ereaders", new { name = " " }, Cancel),
            HttpStatusCode.BadRequest, "invalid-device-name");
    }

    // No 1 s pause after each failure.
    private static void Fast(ServerFixture server)
    {
        ((DeviceSignInService)server.Services.GetRequiredService<IDeviceSignInService>()).FailureDelay = TimeSpan.Zero;
    }

    private static async Task<string> AddEReader(ServerFixture server, string name)
    {
        return (await ReadJson(await server.Client.PostAsJsonAsync("/api/devices/v1/ereaders", new { name }, Cancel))).GetProperty("password").GetString();
    }

    // KOReader's Login: its username and md5(password), as KOReader sends them.
    private static Task<HttpResponseMessage> KoAuth(ServerFixture server, string username, string password, string forwardedFor = null)
    {
        HttpClient koreader = server.CreateClient(useCookies: false);
        HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, "/kosync/users/auth");
        if (forwardedFor != null)
        {
            request.Headers.Add("X-Forwarded-For", forwardedFor);
        }
        request.Headers.Add("Accept", "application/vnd.koreader.v1+json");
        request.Headers.Add("x-auth-user", username);
        request.Headers.Add("x-auth-key", Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(password))));
        return koreader.SendAsync(request, Cancel);
    }

    private static async Task<HttpClient> SecondAdmin(ServerFixture server)
    {
        (await server.Client.PostAsJsonAsync("/api/users/v1", new { username = "second", password = "second-password", role = "admin" }, Cancel)).EnsureSuccessStatusCode();
        HttpClient other = server.CreateClient();
        (await other.PostAsJsonAsync("/api/sessions/v1",
            new { username = "second", password = "second-password", installId = "second", deviceName = "Second" }, Cancel)).EnsureSuccessStatusCode();
        return other;
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response, bool success = true)
    {
        string body = await response.Content.ReadAsStringAsync(Cancel);
        if (success)
        {
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {body}");
        }
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        string body = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(response.StatusCode == status, $"{(int)response.StatusCode} {body}");
        Assert.Equal(code, JsonDocument.Parse(body).RootElement.GetProperty("code").GetString());
    }
}

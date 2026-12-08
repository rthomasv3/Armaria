using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Armaria.IntegrationTests;

// Setup, sign-in, the session cookie and bearer header, and default-deny - through the
// real pipeline.
public sealed class AuthApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FreshInstall_SetupCreatesAdminAndSignsIn()
    {
        using ServerFixture server = new ServerFixture();
        HttpClient client = server.Client;

        Assert.True((await GetJson(client, "/api/setup/v1")).GetProperty("required").GetBoolean());

        HttpResponseMessage setup = await server.CompleteSetupAsync(client);
        JsonElement session = await ReadJson(setup);

        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        Assert.Equal("admin", session.GetProperty("user").GetProperty("username").GetString());
        Assert.Equal("admin", session.GetProperty("user").GetProperty("role").GetString());
        Assert.Equal("Test client", session.GetProperty("device").GetProperty("name").GetString());
        string cookie = SetCookie(setup);
        Assert.StartsWith("armaria_session=", cookie);
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=lax", cookie);
        Assert.False((await GetJson(client, "/api/setup/v1")).GetProperty("required").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/libraries/v1", Cancel)).StatusCode);
    }

    [Fact]
    public async Task BehindAnHttpsProxy_TheCookieIsSecure()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        HttpClient direct = server.CreateClient();
        HttpClient proxied = server.CreateClient();
        proxied.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        proxied.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.7");

        Assert.DoesNotContain("secure", SetCookie(await server.SignInAsync(direct)));
        Assert.Contains("secure", SetCookie(await server.SignInAsync(proxied, installId: "proxied")));
    }

    [Fact]
    public async Task Setup_WrongCode_Is401Problem()
    {
        using ServerFixture server = new ServerFixture();

        HttpResponseMessage response = await server.Client.PostAsJsonAsync("/api/setup/v1",
            new { setupCode = "WRONG", username = "a", password = "password1", installId = "x" }, Cancel);

        await AssertProblem(response, HttpStatusCode.Unauthorized, "invalid-setup-code");
        Assert.True((await GetJson(server.Client, "/api/setup/v1")).GetProperty("required").GetBoolean());
    }

    [Fact]
    public async Task Setup_SecondTime_Is409()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();

        HttpResponseMessage again = await server.CompleteSetupAsync(server.CreateClient());

        await AssertProblem(again, HttpStatusCode.Conflict, "setup-complete");
    }

    [Fact]
    public async Task Setup_ConcurrentRequests_CreateOnlyOneAdmin()
    {
        using ServerFixture server = new ServerFixture();

        HttpResponseMessage[] responses = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => server.CompleteSetupAsync(server.CreateClient())));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(3, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task ApiRoutes_RequireASession()
    {
        using ServerFixture server = new ServerFixture();

        await AssertProblem(await server.Client.GetAsync("/api/libraries/v1", Cancel), HttpStatusCode.Unauthorized, "not-signed-in");
        await AssertProblem(await server.Client.GetAsync("/api/sessions/v1/current", Cancel), HttpStatusCode.Unauthorized, "not-signed-in");
        await AssertProblem(await server.Client.DeleteAsync("/api/sessions/v1/current", Cancel), HttpStatusCode.Unauthorized, "not-signed-in");
    }

    [Fact]
    public async Task SignIn_ThenCurrent_ThenSignOut()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.CreateClient())).EnsureSuccessStatusCode();
        HttpClient browser = server.CreateClient();

        HttpResponseMessage signIn = await server.SignInAsync(browser, installId: "second-browser");
        Assert.Equal(HttpStatusCode.Created, signIn.StatusCode);
        Assert.Equal("/api/sessions/v1/current", signIn.Headers.Location?.OriginalString);

        JsonElement current = await GetJson(browser, "/api/sessions/v1/current");
        Assert.Equal("admin", current.GetProperty("user").GetProperty("username").GetString());
        Assert.Equal((await ReadJson(signIn)).GetProperty("id").GetInt64(), current.GetProperty("id").GetInt64());

        HttpResponseMessage signOut = await browser.DeleteAsync("/api/sessions/v1/current", Cancel);
        Assert.Equal(HttpStatusCode.NoContent, signOut.StatusCode);
        Assert.Contains("armaria_session=;", SetCookie(signOut));
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/sessions/v1/current", Cancel)).StatusCode);
    }

    [Fact]
    public async Task SignIn_WrongPasswordOrUser_IsTheSame401()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.CreateClient())).EnsureSuccessStatusCode();

        HttpResponseMessage wrongPassword = await server.SignInAsync(server.Client, password: "not-the-password");
        HttpResponseMessage unknownUser = await server.Client.PostAsJsonAsync("/api/sessions/v1",
            new { username = "nobody", password = "whatever1", installId = "x" }, Cancel);

        await AssertProblem(wrongPassword, HttpStatusCode.Unauthorized, "invalid-credentials");
        await AssertProblem(unknownUser, HttpStatusCode.Unauthorized, "invalid-credentials");
        Assert.Empty(SetCookies(wrongPassword));
    }

    [Fact]
    public async Task BearerToken_WorksLikeTheCookie()
    {
        using ServerFixture server = new ServerFixture();
        HttpClient noCookies = server.CreateClient(useCookies: false);
        HttpResponseMessage setup = await server.CompleteSetupAsync(noCookies);
        string token = SetCookie(setup).Split(';')[0].Substring("armaria_session=".Length);

        HttpClient native = server.CreateClient(useCookies: false);
        native.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Assert.Equal(HttpStatusCode.OK, (await native.GetAsync("/api/libraries/v1", Cancel)).StatusCode);
        native.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "made-up-token");
        Assert.Equal(HttpStatusCode.Unauthorized, (await native.GetAsync("/api/libraries/v1", Cancel)).StatusCode);
    }

    [Fact]
    public async Task UnknownCookie_Is401AndClearsIt()
    {
        using ServerFixture server = new ServerFixture();
        HttpClient client = server.CreateClient(useCookies: false);
        HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, "/api/libraries/v1");
        request.Headers.Add("Cookie", "armaria_session=stale-token");

        HttpResponseMessage response = await client.SendAsync(request, Cancel);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("armaria_session=;", SetCookie(response));
    }

    [Fact]
    public async Task SignIn_IsRateLimited()
    {
        using ServerFixture server = new ServerFixture();
        HttpResponseMessage last = null;

        for (int i = 0; i <= 10; i++)
        {
            last = await server.Client.PostAsJsonAsync("/api/sessions/v1",
                new { username = "nobody", password = "whatever1", installId = "x" }, Cancel);
        }

        await AssertProblem(last, HttpStatusCode.TooManyRequests, "too-many-requests");
    }

    [Fact]
    public async Task MalformedJson_Is400Problem()
    {
        using ServerFixture server = new ServerFixture();

        HttpResponseMessage response = await server.Client.PostAsync("/api/sessions/v1",
            new StringContent("{not json", Encoding.UTF8, "application/json"), Cancel);

        await AssertProblem(response, HttpStatusCode.BadRequest, "invalid-request");
    }

    [Fact]
    public async Task FormPost_NeverReachesSignIn()
    {
        // The CSRF guard: a cross-site HTML form can't send a JSON body.
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.CreateClient())).EnsureSuccessStatusCode();

        HttpResponseMessage response = await server.Client.PostAsync("/api/sessions/v1", new FormUrlEncodedContent(new[]
        {
            new System.Collections.Generic.KeyValuePair<string, string>("username", ServerFixture.AdminUsername),
            new System.Collections.Generic.KeyValuePair<string, string>("password", ServerFixture.AdminPassword),
        }), Cancel);

        Assert.False(response.IsSuccessStatusCode);
        Assert.Empty(SetCookies(response));
    }

    private static async Task<JsonElement> GetJson(HttpClient client, string path)
    {
        HttpResponseMessage response = await client.GetAsync(path, Cancel);
        response.EnsureSuccessStatusCode();
        return await ReadJson(response);
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response)
    {
        string json = await response.Content.ReadAsStringAsync(Cancel);
        return JsonDocument.Parse(json).RootElement;
    }

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        JsonElement problem = await ReadJson(response);
        Assert.Equal((int)status, problem.GetProperty("status").GetInt32());
        Assert.Equal(code, problem.GetProperty("code").GetString());
    }

    private static string[] SetCookies(HttpResponseMessage response)
    {
        return response.Headers.TryGetValues("Set-Cookie", out System.Collections.Generic.IEnumerable<string> values)
            ? values.ToArray()
            : new string[0];
    }

    private static string SetCookie(HttpResponseMessage response)
    {
        return Assert.Single(SetCookies(response));
    }
}

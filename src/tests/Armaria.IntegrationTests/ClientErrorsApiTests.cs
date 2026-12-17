using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.V1;
using Armaria.Server.Logging;
using Armaria.Server.Services;
using Xunit;

namespace Armaria.IntegrationTests;

// The web app's own errors, sent to the server's log.
public sealed class ClientErrorsApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string TodaysFile => LogFileNames.For(DateOnly.FromDateTime(DateTime.Now));

    [Fact]
    public async Task AnySignedInUsersReport_IsInTheLog()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        new UserRepository(server.ConnectionManager).Add(new UserData
        {
            Username = "reader",
            PasswordHash = new PasswordHasher(PasswordHasher.DefaultIterations).Hash("reader-password"),
            Role = UserRole.User,
        });
        HttpClient reader = server.CreateClient();
        (await reader.PostAsJsonAsync("/api/sessions/v1",
            new { username = "reader", password = "reader-password", installId = "reader-tablet" }, Cancel)).EnsureSuccessStatusCode();

        HttpResponseMessage response = await reader.PostAsJsonAsync("/api/client-errors/v1", new
        {
            message = "TypeError: undefined is not an object (evaluating 'a.b')",
            stack = "close@http://localhost/assets/BookReader-abc.js:1:234\n@http://localhost/assets/index-def.js:9:10",
            source = "uncaught error",
            page = "/books/10/read",
            version = "1.2.1",
            screen = "1032x1376",
            installed = false,
            at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        }, Cancel);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        string text = await server.Client.GetStringAsync($"/api/logs/v1/{TodaysFile}", Cancel);
        Assert.Contains(
            "[warn] Web app error from \"reader\" on \"",
            text);
        Assert.Contains(
            "\" (1.2.1, /books/10/read, 1032x1376, uncaught error): TypeError: undefined is not an object (evaluating 'a.b')\n" +
            "    close@http://localhost/assets/BookReader-abc.js:1:234\n" +
            "    @http://localhost/assets/index-def.js:9:10\n",
            text);
    }

    [Fact]
    public async Task SignedOut_Is401_AndNothingIsLogged()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();

        HttpResponseMessage response = await server.CreateClient().PostAsJsonAsync("/api/client-errors/v1", new { message = "Error: from nobody" }, Cancel);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        string text = await server.Client.GetStringAsync($"/api/logs/v1/{TodaysFile}", Cancel);
        Assert.DoesNotContain("from nobody", text);
    }

    [Fact]
    public async Task TooLongOrNotAReport_IsRefused()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string big = "{\"message\":\"" + new string('m', ClientErrorEndpoints.MaxBodyBytes) + "\"}";

        HttpResponseMessage tooLong = await server.Client.PostAsync("/api/client-errors/v1", new StringContent(big, Encoding.UTF8, "application/json"), Cancel);
        HttpResponseMessage notJson = await server.Client.PostAsync("/api/client-errors/v1", new StringContent("oops", Encoding.UTF8, "application/json"), Cancel);
        HttpResponseMessage halfEmoji = await server.Client.PostAsync("/api/client-errors/v1",
            new StringContent("{\"message\":\"Error: half \\ud83d\"}", Encoding.UTF8, "application/json"), Cancel);
        HttpResponseMessage asText = await server.Client.PostAsync("/api/client-errors/v1",
            new StringContent("{\"message\":\"Error: sent as text\"}", Encoding.UTF8, "text/plain"), Cancel);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, notJson.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, halfEmoji.StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, asText.StatusCode);
        string text = await server.Client.GetStringAsync($"/api/logs/v1/{TodaysFile}", Cancel);
        Assert.DoesNotContain("Web app error", text);
        Assert.DoesNotContain("[error]", text);
    }
}

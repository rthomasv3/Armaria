using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Logging;
using Armaria.Server.Services;
using Xunit;

namespace Armaria.IntegrationTests;

public sealed class LogsApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string TodaysFile => LogFileNames.For(DateOnly.FromDateTime(DateTime.Now));

    [Fact]
    public async Task Admin_ListsAndReadsTodaysLog()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();

        JsonElement list = await ReadJson(await server.Client.GetAsync("/api/logs/v1", Cancel));
        JsonElement file = Assert.Single(list.GetProperty("files").EnumerateArray());
        Assert.Equal(TodaysFile, file.GetProperty("name").GetString());

        HttpResponseMessage response = await server.Client.GetAsync($"/api/logs/v1/{TodaysFile}", Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        string text = await response.Content.ReadAsStringAsync(Cancel);
        Assert.Matches(new Regex(@"^\[\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3} [+-]\d\d:\d\d\] \[info\] Microsoft\.Hosting\.Lifetime: Now listening on", RegexOptions.Multiline), text);
        Assert.Contains("[warn] Setup required: open Armaria in a browser and enter the setup code from ARMARIA_SETUP_CODE.", text);
        Assert.Contains("[info] Setup complete: created admin admin", text);
        Assert.DoesNotContain(ServerFixture.SetupCode, text);
        Assert.DoesNotContain(ServerFixture.AdminPassword, text);
    }

    [Fact]
    public async Task FailedAndRateLimitedSignIns_AreLoggedWithoutPasswords()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        HttpClient guesser = server.CreateClient();
        for (int i = 0; i < 12; i++)
        {
            await guesser.PostAsJsonAsync("/api/sessions/v1",
                new { username = "admin", password = $"guess-number-{i}", installId = "x" }, Cancel);
        }

        string text = await server.Client.GetStringAsync($"/api/logs/v1/{TodaysFile}", Cancel);

        Assert.Contains("[warn] Sign-in failed for \"admin\" from 127.0.0.1", text);
        Assert.DoesNotContain("guess-number", text);
        Assert.Single(Regex.Matches(text, @"\[warn\] Too many sign-in attempts from 127\.0\.0\.1"));
    }

    [Fact]
    public async Task NonAdmin_IsForbidden_SignedOut_Is401()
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

        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/logs/v1", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync($"/api/logs/v1/{TodaysFile}", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.CreateClient().GetAsync("/api/logs/v1", Cancel)).StatusCode);
    }

    [Theory]
    [InlineData("armaria-2001-01-01.log")]
    [InlineData("..%2Farmaria.db")]
    [InlineData("armaria.db")]
    public async Task UnknownOrNonLogFile_Is404(string name)
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        File.WriteAllText(Path.Combine(server.LogsDirectory, "armaria.db"), "not a log");

        HttpResponseMessage response = await server.Client.GetAsync($"/api/logs/v1/{name}", Cancel);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement.Clone();
    }
}

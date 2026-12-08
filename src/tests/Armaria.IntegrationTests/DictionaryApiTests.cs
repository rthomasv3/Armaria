using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Armaria.IntegrationTests;

// The dictionary endpoint through the real host: the JSON the reader draws from, its error
// code and the session check.
public sealed class DictionaryApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Define_GivesAnEntryPerHeadword()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();

        HttpResponseMessage response = await server.Client.GetAsync("/api/dictionary/v1?word=acknowledged", Cancel);
        string body = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {body}");
        JsonElement json = JsonDocument.Parse(body).RootElement;

        Assert.Equal("acknowledged", json.GetProperty("word").GetString());
        JsonElement entries = json.GetProperty("entries");
        Assert.Equal(new[] { "acknowledged", "acknowledge" }, entries.EnumerateArray().Select(e => e.GetProperty("headword").GetString()));
        JsonElement verb = entries[1].GetProperty("groups")[0];
        Assert.Equal("verb", verb.GetProperty("partOfSpeech").GetString());
        JsonElement first = verb.GetProperty("senses")[0];
        Assert.Equal("declare to be true or admit the existence or reality or truth of", first.GetProperty("definition").GetString());
        Assert.Equal("He admitted his errors", first.GetProperty("examples")[0].GetString());
    }

    [Fact]
    public async Task NothingFound_IsAnEmptyList()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();

        HttpResponseMessage response = await server.Client.GetAsync("/api/dictionary/v1?word=Netherfield", Cancel);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement.GetProperty("entries").GetArrayLength());
    }

    [Fact]
    public async Task TooManyWords_OrNone_AreInvalid_AndSignedOutIsRefused()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();

        foreach (string url in new[] { "/api/dictionary/v1?word=one%20two%20three%20four", "/api/dictionary/v1" })
        {
            HttpResponseMessage response = await server.Client.GetAsync(url, Cancel);
            string body = await response.Content.ReadAsStringAsync(Cancel);
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{url}: {(int)response.StatusCode} {body}");
            Assert.Equal("invalid-word", JsonDocument.Parse(body).RootElement.GetProperty("code").GetString());
        }

        using HttpClient signedOut = new HttpClient { BaseAddress = server.Client.BaseAddress };
        Assert.Equal(HttpStatusCode.Unauthorized, (await signedOut.GetAsync("/api/dictionary/v1?word=possession", Cancel)).StatusCode);
    }
}

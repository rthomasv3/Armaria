using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Armaria.IntegrationTests;

// Reading settings through the real host: per device (each sign-in's install is its own
// device), the defaults until a device saves, and the problem code for a bad set.
public sealed class ReadingSettingsApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;
    private const string Path = "/api/reading-settings/v1";

    [Fact]
    public async Task EachDevice_KeepsItsOwn()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client, "phone")).EnsureSuccessStatusCode();
        HttpClient tablet = server.CreateClient();
        (await server.SignInAsync(tablet, installId: "tablet")).EnsureSuccessStatusCode();

        JsonElement defaults = await ReadJson(await server.Client.GetAsync(Path, Cancel));
        Assert.Equal(JsonValueKind.Null, defaults.GetProperty("theme").ValueKind);
        Assert.Equal("source-serif", defaults.GetProperty("font").GetString());
        Assert.Equal(JsonValueKind.Null, defaults.GetProperty("updatedAt").ValueKind);

        JsonElement saved = await ReadJson(await server.Client.PutAsJsonAsync(Path, Settings("sepia", 130), Cancel));
        Assert.Equal("sepia", saved.GetProperty("theme").GetString());
        Assert.Equal(130, saved.GetProperty("size").GetInt32());
        Assert.True(saved.GetProperty("updatedAt").GetInt64() > 0);

        JsonElement phone = await ReadJson(await server.Client.GetAsync(Path, Cancel));
        Assert.Equal("sepia", phone.GetProperty("theme").GetString());
        Assert.Equal("justify", phone.GetProperty("align").GetString());
        Assert.False(phone.GetProperty("showTime").GetBoolean());
        Assert.Equal("rtl", phone.GetProperty("comicDirection").GetString());
        Assert.True(phone.GetProperty("comicShift").GetBoolean());
        JsonElement other = await ReadJson(await tablet.GetAsync(Path, Cancel));
        Assert.Equal(JsonValueKind.Null, other.GetProperty("theme").ValueKind);
        Assert.Equal(100, other.GetProperty("size").GetInt32());
    }

    [Fact]
    public async Task Problems_HaveTheirCodes()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();

        await AssertProblem(await server.Client.PutAsJsonAsync(Path, Settings("beige", 100), Cancel), HttpStatusCode.BadRequest, "invalid-settings");
        await AssertProblem(await server.Client.PutAsJsonAsync(Path, new { theme = "dark", size = 100 }, Cancel),
            HttpStatusCode.BadRequest, "invalid-settings");
        HttpClient signedOut = server.CreateClient(useCookies: false);
        await AssertProblem(await signedOut.GetAsync(Path, Cancel), HttpStatusCode.Unauthorized, "not-signed-in");
    }

    private static object Settings(string theme, int size)
    {
        return new
        {
            theme, tint = 20, font = "literata", size, spacing = "loose", margins = "wide", align = "justify", hyphenate = true,
            layout = "pages", spreads = false, animated = true, showTime = false, showPercent = true, showBar = true,
            pdfLayout = "scroll", pdfDarkPages = false, comicDirection = "rtl", comicLayout = "pages", comicShift = true,
        };
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response)
    {
        string body = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        string body = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(response.StatusCode == status, $"{(int)response.StatusCode} {body}");
        Assert.Equal(code, JsonDocument.Parse(body).RootElement.GetProperty("code").GetString());
    }
}

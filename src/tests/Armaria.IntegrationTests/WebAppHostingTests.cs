using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Xunit;

namespace Armaria.IntegrationTests;

public sealed class WebAppHostingTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/books/12")]
    [InlineData("/libraries/3/series")]
    public async Task AppRoutes_ServeIndexHtml(string path)
    {
        using ServerFixture server = new ServerFixture();

        HttpResponseMessage response = await server.Client.GetAsync(path, TestContext.Current.CancellationToken);
        string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Armaria test app", html);
    }

    // Files that keep their names across builds are checked with the server every time, so a
    // proxy in front (Cloudflare) never hands out an old service worker or index.html; hashed
    // build files are kept for good.
    [Theory]
    [InlineData("/", "no-cache")]
    [InlineData("/books/12", "no-cache")]
    [InlineData("/index.html", "no-cache")]
    [InlineData("/sw.js", "no-cache")]
    [InlineData("/manifest.webmanifest", "no-cache")]
    [InlineData("/assets/index-CfWiLL_Q.js", "public, max-age=31536000, immutable")]
    public async Task WebAppFiles_SayHowLongTheyMayBeCached(string path, string cacheControl)
    {
        using ServerFixture server = new ServerFixture();
        File.WriteAllText(Path.Combine(server.WebRoot, "sw.js"), "const VERSION = 'test';");
        File.WriteAllText(Path.Combine(server.WebRoot, "manifest.webmanifest"), "{}");
        Directory.CreateDirectory(Path.Combine(server.WebRoot, "assets"));
        File.WriteAllText(Path.Combine(server.WebRoot, "assets", "index-CfWiLL_Q.js"), "export {};");

        HttpResponseMessage response = await server.Client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(cacheControl, response.Headers.CacheControl?.ToString());
    }

    [Theory]
    [InlineData("/api/nothing/v1")]
    [InlineData("/api/libraries/v1/unknown/deeper")]
    public async Task UnknownApiPaths_Return404_NotIndexHtml(string path)
    {
        using ServerFixture server = new ServerFixture();

        HttpResponseMessage response = await server.Client.GetAsync(path, TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("Armaria test app", body);
    }
}

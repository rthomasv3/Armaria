using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using SkiaSharp;
using Xunit;

namespace Armaria.IntegrationTests.Scanning;

// OPDS page streaming over a real scanned CBZ (the 40-page sample comic): the stream link on
// the entry, pages by index as JPEG or the original, and KOReader's page requests counted as
// its reading.
public sealed class OpdsPageStreamingTests
{
    private const string KoReader = "KOReader/2026.07.1 (Kobo_storm; Linux; arm; https://github.com/koreader/koreader) LuaSocket/3.1.0";
    private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";
    private static readonly XNamespace Pse = "http://vaemendis.net/opds-pse/ns";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheEntry_StreamsItsPages_InOrder()
    {
        using ServerFixture server = new ServerFixture();
        Comic comic = await ScanSampleComicAsync(server);
        HttpClient opds = await EReader(server);

        XElement link = await StreamLink(opds, comic);
        Assert.Equal("image/jpeg", (string)link.Attribute("type"));
        Assert.Equal("40", (string)link.Attribute(Pse + "count"));
        Assert.Null(link.Attribute(Pse + "lastRead"));
        string template = (string)link.Attribute("href");
        Assert.Equal($"/opds/books/{comic.BookId}/files/{comic.FileId}/pages/{{pageNumber}}?width={{maxWidth}}", template);

        // At a width narrower than the page: JPEG at the step above it.
        HttpResponseMessage shrunk = await opds.GetAsync(Page(template, 0, "300"), Cancel);
        Assert.Equal("image/jpeg", shrunk.Content.Headers.ContentType?.MediaType);
        using (SKBitmap bitmap = SKBitmap.Decode(await shrunk.Content.ReadAsByteArrayAsync(Cancel)))
        {
            Assert.Equal(320, bitmap.Width);
        }

        // Wider than the page, or no width filled in: the original, the same bytes and order
        // as the app's pages.
        foreach (int n in new[] { 0, 5, 39 })
        {
            byte[] app = await server.Client.GetByteArrayAsync($"{comic.Pages}/{n}", Cancel);
            Assert.Equal(app, await opds.GetByteArrayAsync(Page(template, n, "5000"), Cancel));
            Assert.Equal(app, await opds.GetByteArrayAsync(Page(template, n, "{maxWidth}"), Cancel));
        }

        Assert.Equal(HttpStatusCode.NotFound, (await opds.GetAsync(Page(template, 40, "600"), Cancel)).StatusCode);
        HttpResponseMessage signedOut = await server.CreateClient(useCookies: false).GetAsync(Page(template, 0, "600"), Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, signedOut.StatusCode);
    }

    [Fact]
    public async Task APage_RevalidatesByItsTag()
    {
        using ServerFixture server = new ServerFixture();
        Comic comic = await ScanSampleComicAsync(server);
        HttpClient opds = await EReader(server);
        string url = Page(comic.Template, 3, "640");
        HttpResponseMessage first = await opds.GetAsync(url, Cancel);

        using HttpRequestMessage again = new HttpRequestMessage(HttpMethod.Get, url);
        again.Headers.IfNoneMatch.Add(first.Headers.ETag);
        HttpResponseMessage unchanged = await opds.SendAsync(again, Cancel);

        Assert.Equal(HttpStatusCode.NotModified, unchanged.StatusCode);
        // Not the app's WebP page at the same width.
        HttpResponseMessage app = await server.Client.GetAsync($"{comic.Pages}/3?width=640", Cancel);
        Assert.NotEqual(app.Headers.ETag, first.Headers.ETag);
    }

    [Fact]
    public async Task KOReadersPages_AreItsReading_AndTheLastOneFinishes()
    {
        using ServerFixture server = new ServerFixture();
        Comic comic = await ScanSampleComicAsync(server);
        HttpClient other = await EReader(server);
        HttpClient koreader = await EReader(server);
        koreader.DefaultRequestHeaders.UserAgent.ParseAdd(KoReader);

        // Another app may fetch ahead, and HEAD isn't reading: neither records anything.
        (await other.GetAsync(Page(comic.Template, 10, "600"), Cancel)).EnsureSuccessStatusCode();
        (await koreader.SendAsync(new HttpRequestMessage(HttpMethod.Head, Page(comic.Template, 12, "600")), Cancel)).EnsureSuccessStatusCode();
        Assert.Equal("unread", (await Progress(server, comic)).GetProperty("status").GetString());

        // Resuming: KOReader opens on the first page, then the one it resumes at.
        (await koreader.GetAsync(Page(comic.Template, 0, "600"), Cancel)).EnsureSuccessStatusCode();
        (await koreader.GetAsync(Page(comic.Template, 6, "600"), Cancel)).EnsureSuccessStatusCode();
        JsonElement reading = await Progress(server, comic);
        JsonElement place = reading.GetProperty("positions")[0];
        Assert.Equal("in_progress", reading.GetProperty("status").GetString());
        Assert.Equal((6, comic.FileId, "Kobo"), (place.GetProperty("resourceIndex").GetInt32(), place.GetProperty("fileId").GetInt64(),
            place.GetProperty("device").GetString()));

        XElement link = await StreamLink(other, comic);
        Assert.Equal("7", (string)link.Attribute(Pse + "lastRead"));
        Assert.NotNull(link.Attribute(Pse + "lastReadDate"));

        (await koreader.GetAsync(Page(comic.Template, 39, "600"), Cancel)).EnsureSuccessStatusCode();
        JsonElement finished = await Progress(server, comic);
        Assert.Equal("finished", finished.GetProperty("status").GetString());
        Assert.Equal(39, finished.GetProperty("positions")[0].GetProperty("resourceIndex").GetInt32());
        // Nothing to resume once it's finished.
        Assert.Null((await StreamLink(other, comic)).Attribute(Pse + "lastRead"));
    }

    private sealed record Comic(long LibraryId, long BookId, long FileId, string Pages, string Template);

    private static string Page(string template, int n, string width)
    {
        return template.Replace("{pageNumber}", n.ToString()).Replace("{maxWidth}", width);
    }

    private static async Task<XElement> StreamLink(HttpClient opds, Comic comic)
    {
        HttpResponseMessage response = await opds.GetAsync($"/opds/libraries/{comic.LibraryId}/recent", Cancel);
        string body = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(response.IsSuccessStatusCode, body);
        XElement entry = Assert.Single(XDocument.Parse(body).Root.Elements(Atom + "entry"));
        return Assert.Single(entry.Elements(Atom + "link"), l => (string)l.Attribute("rel") == "http://vaemendis.net/opds-pse/stream");
    }

    private static async Task<JsonElement> Progress(ServerFixture server, Comic comic)
    {
        return JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1/{comic.BookId}/progress", Cancel)).RootElement;
    }

    // An OPDS client signed in with a fresh e-reader of the admin's, named Kobo.
    private static async Task<HttpClient> EReader(ServerFixture server)
    {
        HttpResponseMessage added = await server.Client.PostAsJsonAsync("/api/devices/v1/ereaders", new { name = "Kobo" }, Cancel);
        string password = JsonDocument.Parse(await added.Content.ReadAsStringAsync(Cancel)).RootElement.GetProperty("password").GetString();
        HttpClient opds = server.CreateClient(useCookies: false);
        opds.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ServerFixture.AdminUsername}:{password}")));
        return opds;
    }

    // Scans a Comics library holding the sample.
    private static async Task<Comic> ScanSampleComicAsync(ServerFixture server)
    {
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string root = Path.Combine(server.LibraryRoot, "Comics");
        SampleFiles.Comic(Path.Combine(root, "Harbor Lights", "Harbor Lights v01.cbz"));
        HttpResponseMessage created = await server.Client.PostAsJsonAsync("/api/libraries/v1",
            new { name = "Comics", rootPath = root, type = "comics" }, Cancel);
        created.EnsureSuccessStatusCode();
        long libraryId = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Cancel)).RootElement.GetProperty("id").GetInt64();

        JsonElement books = default;
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        while (books.ValueKind == JsonValueKind.Undefined || books.GetArrayLength() != 1)
        {
            Assert.True(DateTime.UtcNow < deadline, "The scan didn't finish in time.");
            await Task.Delay(50, Cancel);
            books = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1?libraryId={libraryId}", Cancel))
                .RootElement.GetProperty("books").Clone();
        }
        long bookId = books[0].GetProperty("id").GetInt64();
        JsonElement details = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1/{bookId}", Cancel)).RootElement;
        long fileId = details.GetProperty("editions")[0].GetProperty("files")[0].GetProperty("id").GetInt64();
        return new Comic(libraryId, bookId, fileId, $"/api/books/v1/{bookId}/files/{fileId}/pages",
            $"/opds/books/{bookId}/files/{fileId}/pages/{{pageNumber}}?width={{maxWidth}}");
    }
}

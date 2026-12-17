using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Armaria.Server.Logging;
using SkiaSharp;
using Xunit;

namespace Armaria.IntegrationTests.Scanning;

// An EPUB in a Comics library, scanned from disk: a volume read by page in the app, by page
// streaming, and as an EPUB (one chapter for each page) by an e-reader that syncs.
public sealed class ComicEpubApiTests
{
    private const int Pages = 6;
    private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";
    private static readonly XNamespace Pse = "http://vaemendis.net/opds-pse/ns";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task InAComicsLibrary_ItsAVolume_WithPages()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string root = Path.Combine(server.LibraryRoot, "Comics");
        string path = SampleFiles.ComicEpub(Path.Combine(root, "Harbor Lights", "Harbor Lights v01.epub"), Pages);
        (long libraryId, long bookId) = await ScanAsync(server, "Comics", root, "comics");

        JsonElement details = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1/{bookId}", Cancel)).RootElement;
        JsonElement file = details.GetProperty("editions")[0].GetProperty("files")[0];
        Assert.Equal(("epub", true), (file.GetProperty("format").GetString(), file.GetProperty("comicPages").GetBoolean()));
        Assert.Equal("Harbor Lights (Manga) Volume 1", details.GetProperty("title").GetString());
        Assert.Equal(("Harbor Lights", 1), (details.GetProperty("comic").GetProperty("seriesName").GetString(),
            details.GetProperty("comic").GetProperty("volumeNumber").GetInt32()));
        string pages = $"/api/books/v1/{bookId}/files/{file.GetProperty("id").GetInt64()}/pages";

        // The pages are the spine's, cover first, each naming its image inside the EPUB.
        JsonElement list = JsonDocument.Parse(await server.Client.GetStringAsync(pages, Cancel)).RootElement;
        Assert.Equal("rtl", list.GetProperty("readingDirection").GetString());
        Assert.Equal(
            new[] { "OEBPS/image/z-cover.jpg", "OEBPS/image/i-001.jpg", "OEBPS/image/i-002.jpg", "OEBPS/image/i-003.jpg", "OEBPS/image/i-004.jpg", "OEBPS/image/i-005.jpg" },
            list.GetProperty("pages").EnumerateArray().Select(p => p.GetProperty("entry").GetString()));
        Assert.Equal(SampleFiles.ComicPageWidth, list.GetProperty("pages")[0].GetProperty("width").GetInt32());

        HttpResponseMessage original = await server.Client.GetAsync($"{pages}/1", Cancel);
        Assert.Equal("image/jpeg", original.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Entry(path, "OEBPS/image/i-001.jpg"), await original.Content.ReadAsByteArrayAsync(Cancel));
        HttpResponseMessage shrunk = await server.Client.GetAsync($"{pages}/1?width=300", Cancel);
        Assert.Equal("image/webp", shrunk.Content.Headers.ContentType?.MediaType);
        using (SKBitmap bitmap = SKBitmap.Decode(await shrunk.Content.ReadAsByteArrayAsync(Cancel)))
        {
            Assert.Equal(320, bitmap.Width);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await server.Client.GetAsync($"{pages}/{Pages}", Cancel)).StatusCode);

        // The download is the EPUB itself.
        HttpResponseMessage download = await server.Client.GetAsync(pages.Replace("/pages", "/download"), Cancel);
        Assert.Equal("application/epub+zip", download.Content.Headers.ContentType?.MediaType);
        Assert.Equal(await File.ReadAllBytesAsync(path, Cancel), await download.Content.ReadAsByteArrayAsync(Cancel));

        // OPDS: the EPUB to download, and its pages to stream.
        HttpClient opds = await EReader(server, out _);
        XElement entry = Assert.Single(XDocument.Parse(await opds.GetStringAsync($"/opds/libraries/{libraryId}/recent", Cancel)).Root.Elements(Atom + "entry"));
        XElement acquisition = Assert.Single(entry.Elements(Atom + "link"), l => (string)l.Attribute("rel") == "http://opds-spec.org/acquisition");
        Assert.Equal("application/epub+zip", (string)acquisition.Attribute("type"));
        XElement stream = Assert.Single(entry.Elements(Atom + "link"), l => (string)l.Attribute("rel") == "http://vaemendis.net/opds-pse/stream");
        Assert.Equal($"{Pages}", (string)stream.Attribute(Pse + "count"));
        string streamed = ((string)stream.Attribute("href")).Replace("{pageNumber}", "1").Replace("{maxWidth}", "5000");
        Assert.Equal(Entry(path, "OEBPS/image/i-001.jpg"), await opds.GetByteArrayAsync(streamed, Cancel));
    }

    [Fact]
    public async Task ProgressIsByPage_AndAnEReadersChapterIsThatPage()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string root = Path.Combine(server.LibraryRoot, "Comics");
        SampleFiles.ComicEpub(Path.Combine(root, "Harbor Lights", "Harbor Lights v01.epub"), Pages);
        (_, long bookId) = await ScanAsync(server, "Comics", root, "comics");
        JsonElement edition = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1/{bookId}", Cancel)).RootElement.GetProperty("editions")[0];
        long fileId = edition.GetProperty("files")[0].GetProperty("id").GetInt64();
        string progress = $"/api/books/v1/{bookId}/editions/{edition.GetProperty("id").GetInt64()}/progress";
        string md5 = Scalar(server, "SELECT koreader_md5 FROM stored_file");
        HttpClient kobo = await EReader(server, out string key);

        // The app saves a page: no part-way through it.
        HttpResponseMessage partWay = await server.Client.PutAsJsonAsync(progress, new { fileId, resourceIndex = 1, progression = 0.5, anchorKind = "none" }, Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, partWay.StatusCode);
        (await server.Client.PutAsJsonAsync(progress, new { fileId, resourceIndex = 1, progression = 0, anchorKind = "none" }, Cancel)).EnsureSuccessStatusCode();
        JsonElement place = await Place(server, bookId);
        Assert.Equal((1, 2d / Pages), (place.GetProperty("resourceIndex").GetInt32(), place.GetProperty("totalProgression").GetDouble()));

        // KOReader, which opened the same file as an EPUB, is sent that page's chapter.
        JsonElement pulled = await Sync(kobo, HttpMethod.Get, $"/kosync/syncs/progress/{md5}", null, key);
        Assert.Equal("/body/DocFragment[2].0", pulled.GetProperty("progress").GetString());

        // Its own place, as it reports one in a fixed-layout EPUB, is the page of that chapter.
        await Sync(kobo, HttpMethod.Put, "/kosync/syncs/progress", Push(md5, "/body/DocFragment[4]/body/svg.0"), key);
        place = await Place(server, bookId);
        Assert.Equal((3, "none", 0d), (place.GetProperty("resourceIndex").GetInt32(), place.GetProperty("anchorKind").GetString(), place.GetProperty("progression").GetDouble()));
        Assert.Equal("in_progress", await Status(server, bookId));

        await Sync(kobo, HttpMethod.Put, "/kosync/syncs/progress", Push(md5, $"/body/DocFragment[{Pages}]/body/svg.0"), key);
        Assert.Equal("finished", await Status(server, bookId));
    }

    // The same file in a Books library is an EPUB like any other.
    [Fact]
    public async Task InABooksLibrary_ItsABook()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string root = Path.Combine(server.LibraryRoot, "Books");
        SampleFiles.ComicEpub(Path.Combine(root, "Harbor Lights", "Harbor Lights.epub"), Pages);
        (_, long bookId) = await ScanAsync(server, "Books", root, "books");

        JsonElement file = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1/{bookId}", Cancel)).RootElement
            .GetProperty("editions")[0].GetProperty("files")[0];
        Assert.Equal(("epub", false), (file.GetProperty("format").GetString(), file.GetProperty("comicPages").GetBoolean()));
        HttpResponseMessage pages = await server.Client.GetAsync($"/api/books/v1/{bookId}/files/{file.GetProperty("id").GetInt64()}/pages", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, pages.StatusCode);
    }

    // An EPUB of text in a Comics library is refused, with the reason in the log.
    [Fact]
    public async Task ABookOfText_IsntImported()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string root = Path.Combine(server.LibraryRoot, "Comics");
        SampleFiles.Epub(Path.Combine(root, "Dune", "Dune v01.epub"), new SampleFiles.Book { Title = "Dune", Author = "Frank Herbert" });
        SampleFiles.ComicEpub(Path.Combine(root, "Harbor Lights", "Harbor Lights v01.epub"), Pages);

        (_, long bookId) = await ScanAsync(server, "Comics", root, "comics");

        JsonElement details = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1/{bookId}", Cancel)).RootElement;
        Assert.Equal("Harbor Lights", details.GetProperty("comic").GetProperty("seriesName").GetString());
        string log = await server.Client.GetStringAsync($"/api/logs/v1/{LogFileNames.For(DateOnly.FromDateTime(DateTime.Now))}", Cancel);
        Assert.Contains("[warn] Can't import \"Dune/Dune v01.epub\" in library \"Comics\": Not a comic EPUB: the page 'OEBPS/ch1.xhtml' has no picture. "
            + "EPUB books belong in a Books library.", log);
    }

    // Adds the library and waits for its one book.
    private static async Task<(long LibraryId, long BookId)> ScanAsync(ServerFixture server, string name, string root, string type)
    {
        HttpResponseMessage created = await server.Client.PostAsJsonAsync("/api/libraries/v1", new { name, rootPath = root, type }, Cancel);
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
        return (libraryId, books[0].GetProperty("id").GetInt64());
    }

    private static async Task<JsonElement> Place(ServerFixture server, long bookId)
    {
        return JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1/{bookId}/progress", Cancel)).RootElement.GetProperty("positions")[0];
    }

    private static async Task<string> Status(ServerFixture server, long bookId)
    {
        return JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1/{bookId}/progress", Cancel)).RootElement.GetProperty("status").GetString();
    }

    // A client with no cookies, signed in to OPDS as a fresh e-reader of the admin's; `key`
    // is what the same e-reader sends to progress sync (the md5 of its password).
    private static Task<HttpClient> EReader(ServerFixture server, out string key)
    {
        HttpResponseMessage added = server.Client.PostAsJsonAsync("/api/devices/v1/ereaders", new { name = "Kobo" }, Cancel).GetAwaiter().GetResult();
        string password = JsonDocument.Parse(added.Content.ReadAsStringAsync(Cancel).GetAwaiter().GetResult()).RootElement.GetProperty("password").GetString();
        key = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(password)));
        HttpClient client = server.CreateClient(useCookies: false);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ServerFixture.AdminUsername}:{password}")));
        return Task.FromResult(client);
    }

    private static string Push(string document, string progress)
    {
        return JsonSerializer.Serialize(new { document, progress, percentage = 0.5, device = "Kobo_storm", device_id = "0A1B2C3D4E5F40718293A4B5C6D7E8F9" });
    }

    // KOReader's request: the vendor Accept, JSON, x-auth-user and x-auth-key.
    private static async Task<JsonElement> Sync(HttpClient client, HttpMethod method, string url, string body, string key)
    {
        HttpRequestMessage request = new HttpRequestMessage(method, url);
        request.Headers.Add("Accept", "application/vnd.koreader.v1+json");
        request.Headers.Add("x-auth-user", ServerFixture.AdminUsername);
        request.Headers.Add("x-auth-key", key);
        if (body != null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }
        HttpResponseMessage response = await client.SendAsync(request, Cancel);
        string text = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(response.IsSuccessStatusCode, text);
        return JsonDocument.Parse(text).RootElement;
    }

    private static string Scalar(ServerFixture server, string sql)
    {
        using Microsoft.Data.Sqlite.SqliteConnection connection = server.ConnectionManager.CreateConnection();
        using Microsoft.Data.Sqlite.SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar()?.ToString();
    }

    private static byte[] Entry(string epub, string name)
    {
        using ZipArchive zip = ZipFile.OpenRead(epub);
        using MemoryStream data = new MemoryStream();
        using Stream input = zip.GetEntry(name).Open();
        input.CopyTo(data);
        return data.ToArray();
    }
}

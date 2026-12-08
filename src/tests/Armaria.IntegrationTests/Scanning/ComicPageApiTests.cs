using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using Xunit;

namespace Armaria.IntegrationTests.Scanning;

// The comic page endpoints over a real scanned CBZ (the sample comic, tagged right to left).
public sealed class ComicPageApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PageList_AndPages_OriginalOrShrunk()
    {
        using ServerFixture server = new ServerFixture();
        (string pages, string root) = await ScanSampleComicAsync(server);

        JsonElement list = JsonDocument.Parse(await server.Client.GetStringAsync(pages, Cancel)).RootElement;
        Assert.Equal("rtl", list.GetProperty("readingDirection").GetString());
        Assert.Equal(SampleFiles.ComicPages, list.GetProperty("pages").GetArrayLength());
        JsonElement first = list.GetProperty("pages")[0];
        int width = first.GetProperty("width").GetInt32();
        Assert.True(width > 320);
        Assert.False(first.GetProperty("doublePage").GetBoolean());

        HttpResponseMessage original = await server.Client.GetAsync($"{pages}/0", Cancel);
        HttpResponseMessage shrunk = await server.Client.GetAsync($"{pages}/0?width=300", Cancel);
        HttpResponseMessage wide = await server.Client.GetAsync($"{pages}/0?width={width}", Cancel);

        Assert.Equal(HttpStatusCode.OK, original.StatusCode);
        Assert.Equal("image/jpeg", original.Content.Headers.ContentType?.MediaType);
        byte[] firstPage = await original.Content.ReadAsByteArrayAsync(Cancel);
        Assert.Equal(FirstEntry(Path.Combine(root, "Harbor Lights", "Harbor Lights v01.cbz")), firstPage);
        // Each page names its entry, so a downloaded CBZ is read in the same order.
        using (ZipArchive zip = ZipFile.OpenRead(Path.Combine(root, "Harbor Lights", "Harbor Lights v01.cbz")))
        using (MemoryStream entry = new MemoryStream())
        {
            zip.GetEntry(first.GetProperty("entry").GetString()).Open().CopyTo(entry);
            Assert.Equal(firstPage, entry.ToArray());
        }
        Assert.True(original.Headers.CacheControl.Private);
        Assert.True(original.Headers.CacheControl.NoCache);
        Assert.Equal("image/webp", shrunk.Content.Headers.ContentType?.MediaType);
        using SKBitmap bitmap = SKBitmap.Decode(await shrunk.Content.ReadAsByteArrayAsync(Cancel));
        Assert.Equal(320, bitmap.Width);
        Assert.Equal(original.Headers.ETag, wide.Headers.ETag);
        Assert.NotEqual(original.Headers.ETag, shrunk.Headers.ETag);
    }

    // Reopening a comic: each page revalidates to a 304 with no body.
    [Fact]
    public async Task Page_RevalidatesByItsTag()
    {
        using ServerFixture server = new ServerFixture();
        (string pages, _) = await ScanSampleComicAsync(server);
        HttpResponseMessage first = await server.Client.GetAsync($"{pages}/5?width=640", Cancel);

        using HttpRequestMessage again = new HttpRequestMessage(HttpMethod.Get, $"{pages}/5?width=640");
        again.Headers.IfNoneMatch.Add(first.Headers.ETag);
        HttpResponseMessage unchanged = await server.Client.SendAsync(again, Cancel);

        Assert.Equal(HttpStatusCode.NotModified, unchanged.StatusCode);
        Assert.Equal(first.Headers.ETag, unchanged.Headers.ETag);
        Assert.Empty(await unchanged.Content.ReadAsByteArrayAsync(Cancel));
    }

    [Fact]
    public async Task BadRequests()
    {
        using ServerFixture server = new ServerFixture();
        (string pages, _) = await ScanSampleComicAsync(server);

        Assert.Equal(HttpStatusCode.NotFound, (await server.Client.GetAsync($"{pages}/40", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await server.Client.GetAsync($"{pages}/-1", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await server.Client.GetAsync($"{pages}/0?width=0", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await server.Client.GetAsync(pages.Replace("/files/", "/files/9"), Cancel)).StatusCode);
        HttpClient signedOut = server.CreateClient(useCookies: false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await signedOut.GetAsync(pages, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await signedOut.GetAsync($"{pages}/0", Cancel)).StatusCode);
    }

    // Scans a Comics library holding the sample; returns its page list's URL.
    private static async Task<(string Pages, string Root)> ScanSampleComicAsync(ServerFixture server)
    {
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string root = Path.Combine(server.LibraryRoot, "Comics");
        SampleFiles.Comic(Path.Combine(root, "Harbor Lights", "Harbor Lights v01.cbz"));
        HttpResponseMessage created = await server.Client.PostAsJsonAsync("/api/libraries/v1",
            new { name = "Comics", rootPath = root, type = "comics" }, Cancel);
        created.EnsureSuccessStatusCode();
        long libraryId = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Cancel)).RootElement.GetProperty("id").GetInt64();

        JsonElement book = default;
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        bool found = false;
        while (!found && DateTime.UtcNow < deadline)
        {
            JsonElement books = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1?libraryId={libraryId}", Cancel))
                .RootElement.GetProperty("books").Clone();
            found = books.GetArrayLength() == 1;
            book = found ? books[0] : default;
            if (!found)
            {
                await Task.Delay(50, Cancel);
            }
        }
        Assert.True(found, "The scan didn't finish in time.");
        long bookId = book.GetProperty("id").GetInt64();
        JsonElement details = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1/{bookId}", Cancel)).RootElement;
        long fileId = details.GetProperty("editions")[0].GetProperty("files")[0].GetProperty("id").GetInt64();
        return ($"/api/books/v1/{bookId}/files/{fileId}/pages", root);
    }

    // The first page by the zip's natural order: the sample's pages are already named in order.
    private static byte[] FirstEntry(string cbz)
    {
        using ZipArchive zip = ZipFile.OpenRead(cbz);
        ZipArchiveEntry first = null;
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            bool page = entry.Name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || entry.Name.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase);
            if (page && (first == null || string.CompareOrdinal(entry.FullName, first.FullName) < 0))
            {
                first = entry;
            }
        }
        using MemoryStream data = new MemoryStream();
        using Stream input = first.Open();
        input.CopyTo(data);
        return data.ToArray();
    }
}

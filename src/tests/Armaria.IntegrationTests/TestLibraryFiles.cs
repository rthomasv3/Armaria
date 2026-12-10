using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using Xunit;

namespace Armaria.IntegrationTests;

// Real files for a test server to scan: a small EPUB that carries its own details, a CBZ
// of three pages, and adding a library and waiting for its first scan.
internal static class TestLibraryFiles
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // As the admin (server.Client, once setup is done). Returns the library's id once its
    // first scan has finished.
    public static async Task<long> AddLibraryAsync(ServerFixture server, string name, string root, string type)
    {
        HttpResponseMessage created = await server.Client.PostAsJsonAsync("/api/libraries/v1", new { name, rootPath = root, type }, Cancel);
        long id = (await ReadJson(created)).GetProperty("id").GetInt64();
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        bool done = false;
        while (!done && DateTime.UtcNow < deadline)
        {
            JsonElement status = await ReadJson(await server.Client.GetAsync($"/api/libraries/v1/{id}/scan", Cancel));
            done = status.GetProperty("state").GetString() == "idle" && status.GetProperty("lastScan").ValueKind == JsonValueKind.Object;
            if (!done)
            {
                await Task.Delay(50, Cancel);
            }
        }
        Assert.True(done, $"The {name} scan didn't finish in time.");
        return id;
    }

    public static void WriteEpub(string path, string title, string author, string series, string genre, string tag)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create);
        Add(zip, "mimetype", "application/epub+zip");
        Add(zip, "META-INF/container.xml", @"<?xml version=""1.0""?>
<container version=""1.0"" xmlns=""urn:oasis:names:tc:opendocument:xmlns:container"">
  <rootfiles><rootfile full-path=""OEBPS/content.opf"" media-type=""application/oebps-package+xml""/></rootfiles>
</container>");
        Add(zip, "OEBPS/content.opf", $@"<?xml version=""1.0""?>
<package xmlns=""http://www.idpf.org/2007/opf"" version=""3.0"">
  <metadata xmlns:dc=""http://purl.org/dc/elements/1.1/"">
    <dc:title>{title}</dc:title><dc:creator>{author}</dc:creator>
    <dc:subject>{genre}</dc:subject><dc:subject>{tag}</dc:subject>
    <meta name=""calibre:series"" content=""{series}""/><meta name=""calibre:series_index"" content=""1""/>
  </metadata>
  <manifest><item id=""c1"" href=""c1.xhtml"" media-type=""application/xhtml+xml""/></manifest>
  <spine><itemref idref=""c1""/></spine>
</package>");
        Add(zip, "OEBPS/c1.xhtml", "<html xmlns=\"http://www.w3.org/1999/xhtml\"><body><p>Hello there.</p></body></html>");
    }

    public static void WriteCbz(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using SKBitmap bitmap = new SKBitmap(20, 30);
        bitmap.Erase(SKColors.SteelBlue);
        using SKData jpeg = bitmap.Encode(SKEncodedImageFormat.Jpeg, 80);
        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create);
        for (int i = 1; i <= 3; i++)
        {
            using Stream entry = zip.CreateEntry($"{i:00}.jpg").Open();
            entry.Write(jpeg.ToArray());
        }
    }

    private static void Add(ZipArchive zip, string name, string content)
    {
        using StreamWriter writer = new StreamWriter(zip.CreateEntry(name).Open());
        writer.Write(content);
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response)
    {
        string body = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }
}

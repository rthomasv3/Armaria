using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Metadata.Models;
using SkiaSharp;
using Xunit;

namespace Armaria.IntegrationTests.Metadata;

// The cover picker through the real pipeline: raw-body uploads, real cover files, problem
// codes.
public sealed class CoverPickerApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Upload_IsServedStraightAway_ThenRemoved()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        ImportedIds ids = AddBook(server, "9780765311788");
        server.Metadata.SourceCovers.Add(new SourceCover { Id = "15134395", FromEdition = true, PreviewUrl = "https://covers.openlibrary.org/b/id/15134395-M.jpg" });
        string covers = $"/api/books/v1/{ids.BookId}/editions/{ids.EditionId}";

        JsonElement options = await GetJson(server.Client, covers + "/covers");
        Assert.Equal(JsonValueKind.Null, options.GetProperty("currentCoverUrl").ValueKind);
        Assert.Equal(JsonValueKind.Null, options.GetProperty("embeddedCoverUrl").ValueKind);   // its file isn't on disk
        Assert.Equal("15134395", options.GetProperty("openLibrary")[0].GetProperty("coverId").GetString());

        ByteArrayContent jpeg = new ByteArrayContent(Jpeg(900, 1350));
        jpeg.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");   // ignored: the bytes decide
        HttpResponseMessage uploaded = await server.Client.PostAsync(covers + "/cover", jpeg, Cancel);
        Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
        string coverUrl = JsonDocument.Parse(await uploaded.Content.ReadAsStringAsync(Cancel)).RootElement
            .GetProperty("editions")[0].GetProperty("coverUrl").GetString();
        Assert.EndsWith("-600.jpg", coverUrl);
        HttpResponseMessage image = await server.CreateClient(useCookies: false).GetAsync(coverUrl, Cancel);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("upload", (await GetJson(server.Client, covers + "/covers")).GetProperty("currentSource").GetString());

        HttpResponseMessage removed = await server.Client.DeleteAsync(covers + "/cover", Cancel);
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(await removed.Content.ReadAsStringAsync(Cancel)).RootElement
            .GetProperty("editions")[0].GetProperty("coverUrl").ValueKind);
    }

    [Fact]
    public async Task Problems_HaveStableCodes()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        ImportedIds ids = AddBook(server, null);
        string cover = $"/api/books/v1/{ids.BookId}/editions/{ids.EditionId}/cover";
        byte[] avif = new byte[32];
        avif[3] = 0x20;
        System.Text.Encoding.ASCII.GetBytes("ftypheic").CopyTo(avif, 4);

        await AssertProblem(server.Client.PostAsync(cover, new ByteArrayContent(avif), Cancel), HttpStatusCode.UnsupportedMediaType, "unsupported-image-format");
        await AssertProblem(server.Client.PostAsync(cover, new ByteArrayContent(System.Text.Encoding.ASCII.GetBytes("hello")), Cancel), HttpStatusCode.BadRequest, "invalid-image");
        await AssertProblem(server.Client.PostAsync(cover, new ByteArrayContent(new byte[20 * 1024 * 1024 + 1]), Cancel), HttpStatusCode.RequestEntityTooLarge, "image-too-large");
        await AssertProblem(server.Client.PutAsync(cover, Json("""{"source":"embedded"}"""), Cancel), HttpStatusCode.Conflict, "no-embedded-cover");
        await AssertProblem(server.Client.PutAsync(cover, Json("""{"source":"openlibrary","coverId":"../../etc"}"""), Cancel), HttpStatusCode.BadRequest, "invalid-cover-id");
        await AssertProblem(server.Client.PutAsync(cover, Json("""{"source":"somewhere"}"""), Cancel), HttpStatusCode.BadRequest, "invalid-cover-source");
        Assert.Equal(HttpStatusCode.NotFound, (await server.Client.GetAsync($"/api/books/v1/{ids.BookId}/editions/999/covers", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.CreateClient().PostAsync(cover, new ByteArrayContent(avif), Cancel)).StatusCode);
    }

    private static byte[] Jpeg(int width, int height)
    {
        using SKBitmap bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.SteelBlue);
        using SKData data = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90);
        return data.ToArray();
    }

    private static StringContent Json(string json)
    {
        return new StringContent(json, System.Text.Encoding.UTF8, "application/json");
    }

    private static async Task AssertProblem(Task<HttpResponseMessage> request, HttpStatusCode status, string code)
    {
        HttpResponseMessage response = await request;
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement.GetProperty("code").GetString());
    }

    private static ImportedIds AddBook(ServerFixture server, string isbn)
    {
        long library = new LibraryRepository(server.ConnectionManager).Add(new LibraryData { Name = "Books", RootPath = server.LibraryRoot, Type = LibraryType.Books });
        ImportData data = new ImportData
        {
            Format = FileFormat.Epub,
            StoredFile = new StoredFileData { LibraryId = library, RelativePath = "a.epub", Sha256 = "s", KoreaderMd5 = "m", SizeBytes = 1, ModifiedAt = 1 },
            Book = new BookData { Title = "Mistborn", SortTitle = "Mistborn" },
            Edition = new EditionData { Name = "Standard", Isbn = isbn, LookupState = LookupState.NotFound },
        };
        return new ImportRepository(server.ConnectionManager).Import(data);
    }

    private static async Task<JsonElement> GetJson(HttpClient client, string url)
    {
        return JsonDocument.Parse(await client.GetStringAsync(url, Cancel)).RootElement.Clone();
    }
}

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using Xunit;

namespace Armaria.IntegrationTests.Scanning;

// Comics in the browsing pages: a scanned Comics library's series tiles, series page,
// reading direction, book page place, Next in Series, edits and search.
public sealed class ComicBrowseApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SeriesTiles_CountTheStandardEditionsNumberedBooks()
    {
        using ServerFixture server = new ServerFixture();
        long library = await ScanAsync(server);

        JsonElement page = await GetJson(server, $"/api/libraries/v1/{library}/series");

        Assert.Equal(3, page.GetProperty("total").GetInt32());
        JsonElement[] tiles = page.GetProperty("series").EnumerateArray().ToArray();
        Assert.Equal(new[] { "Station", "Velvet", "Winter" }, tiles.Select(t => t.GetProperty("name").GetString()));
        Assert.Equal((3, "chapter"), (tiles[0].GetProperty("bookCount").GetInt32(), tiles[0].GetProperty("unit").GetString()));
        Assert.Equal((3, "volume"), (tiles[1].GetProperty("bookCount").GetInt32(), tiles[1].GetProperty("unit").GetString()));
        Assert.Equal(5, tiles[1].GetProperty("allBooks").GetInt32());
        Assert.Equal("Velvet v01", tiles[1].GetProperty("book").GetProperty("title").GetString());
        Assert.False(tiles[1].GetProperty("started").GetBoolean());
        Assert.Equal(1, tiles[2].GetProperty("allBooks").GetInt32());

        JsonElement filtered = await GetJson(server, $"/api/libraries/v1/{library}/series?q=vel&sort=name&order=desc");
        Assert.Equal(1, filtered.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await server.Client.GetAsync($"/api/libraries/v1/{library}/series?sort=title", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await server.Client.GetAsync($"/api/libraries/v1/{library + 1}/series", Cancel)).StatusCode);
    }

    // The Filter box ignores accents and case in a series' name, whichever side has them.
    [Fact]
    public async Task SeriesTiles_FilterIgnoresAccents()
    {
        using ServerFixture server = new ServerFixture();
        long library = await ScanAsync(server, "Pokémon/Pokémon v01.cbz");

        foreach (string typed in new[] { "pokemon", "POKÉMON", "kém" })
        {
            JsonElement page = await GetJson(server, $"/api/libraries/v1/{library}/series?q={Uri.EscapeDataString(typed)}");
            Assert.Equal("Pokémon", Assert.Single(page.GetProperty("series").EnumerateArray()).GetProperty("name").GetString());
        }
        JsonElement plain = await GetJson(server, $"/api/libraries/v1/{library}/series?q={Uri.EscapeDataString("vélvet")}");
        Assert.Equal("Velvet", Assert.Single(plain.GetProperty("series").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal(0, (await GetJson(server, $"/api/libraries/v1/{library}/series?q=digimon")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task SeriesPage_EditionsInReadingOrder_AndTheReadingDirection()
    {
        using ServerFixture server = new ServerFixture();
        long library = await ScanAsync(server);
        long velvet = await SeriesId(server, library, "Velvet");
        long station = await SeriesId(server, library, "Station");

        JsonElement series = await GetJson(server, $"/api/series/v1/{velvet}");
        JsonElement[] editions = series.GetProperty("comic").GetProperty("seriesEditions").EnumerateArray().ToArray();
        Assert.Equal(new[] { "Standard", "Deluxe" }, editions.Select(e => e.GetProperty("name").GetString()));
        Assert.Equal(new[] { "Velvet v01", "Velvet v02", "Velvet v03", "Prototype" },
            editions[0].GetProperty("books").EnumerateArray().Select(b => b.GetProperty("book").GetProperty("title").GetString()));
        Assert.Equal(JsonValueKind.Null, editions[0].GetProperty("books")[3].GetProperty("volumeNumber").ValueKind);
        Assert.Equal("volume", editions[0].GetProperty("books")[0].GetProperty("volumeKind").GetString());
        Assert.Equal(5, series.GetProperty("bookCount").GetInt32());

        JsonElement chapters = (await GetJson(server, $"/api/series/v1/{station}")).GetProperty("comic").GetProperty("seriesEditions")[0];
        Assert.Equal(new[] { "1,1", "1,2", ",3" }, chapters.GetProperty("books").EnumerateArray()
            .Select(b => $"{Num(b.GetProperty("volumeNumber"))},{Num(b.GetProperty("chapterNumber"))}"));

        long standard = editions[0].GetProperty("id").GetInt64();
        HttpResponseMessage set = await server.Client.PutAsJsonAsync($"/api/series/v1/{velvet}/editions/{standard}", new { readingDirection = "rtl" }, Cancel);
        Assert.Equal(HttpStatusCode.OK, set.StatusCode);
        Assert.Equal("rtl", (await ReadJson(set)).GetProperty("comic").GetProperty("seriesEditions")[0].GetProperty("readingDirection").GetString());
        Assert.Equal(HttpStatusCode.BadRequest,
            (await server.Client.PutAsJsonAsync($"/api/series/v1/{velvet}/editions/{standard}", new { readingDirection = "up" }, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await server.Client.PutAsJsonAsync($"/api/series/v1/{station}/editions/{standard}", new { readingDirection = "rtl" }, Cancel)).StatusCode);

        long v02 = editions[0].GetProperty("books")[1].GetProperty("book").GetProperty("id").GetInt64();
        JsonElement place = (await GetJson(server, $"/api/books/v1/{v02}")).GetProperty("comic");
        Assert.Equal("Velvet", place.GetProperty("seriesName").GetString());
        Assert.Equal(2, place.GetProperty("volumeNumber").GetDouble());
        Assert.Equal("rtl", place.GetProperty("seriesEditionReadingDirection").GetString());
        Assert.Equal(1, place.GetProperty("previous").GetProperty("volumeNumber").GetDouble());
        Assert.Equal(3, place.GetProperty("next").GetProperty("volumeNumber").GetDouble());
    }

    [Fact]
    public async Task NextInSeries_EditsAndSearch()
    {
        using ServerFixture server = new ServerFixture();
        long library = await ScanAsync(server);
        long velvet = await SeriesId(server, library, "Velvet");
        JsonElement standard = (await GetJson(server, $"/api/series/v1/{velvet}")).GetProperty("comic").GetProperty("seriesEditions")[0];
        long v01 = standard.GetProperty("books")[0].GetProperty("book").GetProperty("id").GetInt64();
        long v02 = standard.GetProperty("books")[1].GetProperty("book").GetProperty("id").GetInt64();
        long prototype = standard.GetProperty("books")[3].GetProperty("book").GetProperty("id").GetInt64();

        (await server.Client.PutAsJsonAsync($"/api/books/v1/{v01}/status", new { status = "finished" }, Cancel)).EnsureSuccessStatusCode();
        JsonElement next = await GetJson(server, "/api/books/v1/next-in-series");
        Assert.Equal(v02, next.GetProperty("books")[0].GetProperty("id").GetInt64());
        JsonElement tile = (await GetJson(server, $"/api/libraries/v1/{library}/series?q=Velvet")).GetProperty("series")[0];
        Assert.Equal((1, true), (tile.GetProperty("finishedCount").GetInt32(), tile.GetProperty("started").GetBoolean()));

        // A number on a Special moves it into the main order, as a volume like its neighbours.
        HttpResponseMessage edited = await server.Client.PutAsJsonAsync($"/api/books/v1/{prototype}",
            new { title = "Prototype", comic = new { volumeNumber = 4, chapterNumber = (double?)null, readingDirection = "ltr" } }, Cancel);
        JsonElement place = (await ReadJson(edited)).GetProperty("comic");
        Assert.Equal((4, "volume", "ltr"), (place.GetProperty("volumeNumber").GetDouble(), place.GetProperty("volumeKind").GetString(),
            place.GetProperty("readingDirection").GetString()));
        Assert.Equal(3, place.GetProperty("previous").GetProperty("volumeNumber").GetDouble());
        Assert.Equal(HttpStatusCode.BadRequest, (await server.Client.PutAsJsonAsync($"/api/books/v1/{prototype}",
            new { title = "Prototype", comic = new { volumeNumber = -1 } }, Cancel)).StatusCode);

        JsonElement search = await GetJson(server, "/api/search/v1?q=velvet&kinds=series");
        JsonElement hit = search.GetProperty("results")[0];
        Assert.Equal(("series", velvet, 5), (hit.GetProperty("kind").GetString(), hit.GetProperty("id").GetInt64(), hit.GetProperty("bookCount").GetInt32()));
    }

    // Velvet: v01-v03 and a Special in Standard, v01 in Deluxe. Station: chapters 1-2 in a
    // volume folder, chapter 3 loose. Winter: a one-shot at the root.
    // `more`: files beyond those, for a test with its own.
    private static async Task<long> ScanAsync(ServerFixture server, params string[] more)
    {
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string root = Path.Combine(server.LibraryRoot, "Comics");
        foreach (string path in new[]
        {
            "Velvet/Velvet v01.cbz", "Velvet/Velvet v02.cbz", "Velvet/Velvet v03.cbz", "Velvet/Prototype.cbz", "Velvet/Deluxe/Velvet v01.cbz",
            "Station/Vol 01/Station ch001.cbz", "Station/Vol 01/Station ch002.cbz", "Station/Station ch003.cbz", "Winter.cbz",
        }.Concat(more))
        {
            WriteCbz(Path.Combine(root, path));
        }
        HttpResponseMessage created = await server.Client.PostAsJsonAsync("/api/libraries/v1", new { name = "Comics", rootPath = root, type = "comics" }, Cancel);
        long id = (await ReadJson(created)).GetProperty("id").GetInt64();

        bool done = false;
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        while (!done && DateTime.UtcNow < deadline)
        {
            JsonElement status = await GetJson(server, $"/api/libraries/v1/{id}/scan");
            done = status.GetProperty("state").GetString() == "idle" && status.GetProperty("lastScan").ValueKind == JsonValueKind.Object;
            if (!done)
            {
                await Task.Delay(50, Cancel);
            }
        }
        Assert.True(done, "The scan didn't finish in time.");
        return id;
    }

    private static void WriteCbz(string path)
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

    private static async Task<long> SeriesId(ServerFixture server, long library, string name)
    {
        JsonElement page = await GetJson(server, $"/api/libraries/v1/{library}/series?q={name}");
        return page.GetProperty("series")[0].GetProperty("id").GetInt64();
    }

    private static string Num(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.Null ? "" : value.GetDouble().ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<JsonElement> GetJson(ServerFixture server, string url)
    {
        return await ReadJson(await server.Client.GetAsync(url, Cancel));
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement.Clone();
    }
}

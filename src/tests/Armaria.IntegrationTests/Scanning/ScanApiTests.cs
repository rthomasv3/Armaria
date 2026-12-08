using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Xunit;

namespace Armaria.IntegrationTests.Scanning;

// Scans running in the background of a real server: adding a library scans it, and the
// Scan button picks up new files.
public sealed class ScanApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task NewLibrary_IsScanned_ThenTheScanButtonFindsNewBooks()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string root = Path.Combine(server.LibraryRoot, "Books");
        SampleFiles.Epub(Path.Combine(root, "H. G. Wells", "The Time Machine", "The Time Machine.epub"),
            new SampleFiles.Book { Title = "The Time Machine", Author = "H. G. Wells" });

        HttpResponseMessage created = await server.Client.PostAsJsonAsync("/api/libraries/v1",
            new { name = "Books", rootPath = root, type = "books" }, Cancel);
        long id = (await ReadJson(created)).GetProperty("id").GetInt64();

        JsonElement first = await WaitForScanAsync(server, id, 0);
        Assert.Equal("complete", first.GetProperty("lastScan").GetProperty("result").GetString());
        Assert.Equal(1, first.GetProperty("lastScan").GetProperty("added").GetInt32());
        Assert.Equal("watcher", first.GetProperty("changeDetection").GetString());

        SampleFiles.Epub(Path.Combine(root, "Mary Shelley", "Frankenstein", "Frankenstein.epub"),
            new SampleFiles.Book { Title = "Frankenstein", Author = "Mary Shelley" });
        HttpResponseMessage started = await server.Client.PostAsync($"/api/libraries/v1/{id}/scan", null, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        Assert.Equal($"/api/libraries/v1/{id}/scan", started.Headers.Location?.ToString());

        long firstFinished = first.GetProperty("lastScan").GetProperty("finishedAt").GetInt64();
        JsonElement second = await WaitForScanAsync(server, id, firstFinished);
        Assert.Equal(1, second.GetProperty("lastScan").GetProperty("added").GetInt32());
        JsonElement books = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1?libraryId={id}", Cancel))
            .RootElement.GetProperty("books");
        Assert.Equal(new[] { "Frankenstein", "The Time Machine" },
            books.EnumerateArray().Select(b => b.GetProperty("title").GetString()).OrderBy(t => t));
    }

    // Comics named by the Comics convention: the sample (tagged right to left) as volume 1, an
    // untagged volume as volume 2 of a Deluxe edition, and a book that doesn't belong.
    [Fact]
    public async Task ComicsLibrary_IsScannedIntoSeries()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string root = Path.Combine(server.LibraryRoot, "Comics");
        SampleFiles.Comic(Path.Combine(root, "Harbor Lights", "Harbor Lights v01.cbz"));
        SampleFiles.UntaggedComic(Path.Combine(root, "Harbor Lights", "Deluxe", "Harbor Lights Deluxe v02.cbz"), 12);
        SampleFiles.Epub(Path.Combine(root, "The Time Machine.epub"), new SampleFiles.Book { Title = "The Time Machine", Author = "H. G. Wells" });

        HttpResponseMessage created = await server.Client.PostAsJsonAsync("/api/libraries/v1",
            new { name = "Comics", rootPath = root, type = "comics" }, Cancel);
        long id = (await ReadJson(created)).GetProperty("id").GetInt64();

        JsonElement scan = await WaitForScanAsync(server, id, 0);
        Assert.Equal("complete", scan.GetProperty("lastScan").GetProperty("result").GetString());
        Assert.Equal(2, scan.GetProperty("lastScan").GetProperty("added").GetInt32());
        Assert.Equal(1, scan.GetProperty("lastScan").GetProperty("problems").GetInt32());
        Assert.Equal("Harbor Lights|Standard|1.0|volume|rtl,Harbor Lights|Deluxe|2.0|volume|", Query(server, @"
            SELECT group_concat(s.name || '|' || se.name || '|' || b.volume_number || '|' || b.volume_kind || '|' || ifnull(b.reading_direction, ''), ',')
            FROM (SELECT * FROM book ORDER BY volume_number) b
            JOIN series_edition se ON se.id = b.series_edition_id JOIN series s ON s.id = se.series_id"));
        Assert.Equal($"{SampleFiles.ComicPages + 12}", Query(server, "SELECT COUNT(*) FROM stored_file_resource"));
        await server.WaitForCoversAsync();
        JsonElement books = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1?libraryId={id}", Cancel))
            .RootElement.GetProperty("books");
        Assert.All(books.EnumerateArray(), b => Assert.Equal(JsonValueKind.String, b.GetProperty("coverUrl").ValueKind));
    }

    [Fact]
    public async Task ScanEndpoints_AreAdminOnly()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.CreateClient())).EnsureSuccessStatusCode();
        new UserRepository(server.ConnectionManager).Add(new UserData
        {
            Username = "reader",
            PasswordHash = new PasswordHasher(PasswordHasher.DefaultIterations).Hash("reader-password"),
            Role = UserRole.User,
        });
        long id = new LibraryRepository(server.ConnectionManager).Add(new LibraryData { Name = "Books", RootPath = server.LibraryRoot, Type = LibraryType.Books });
        HttpClient reader = server.CreateClient();
        (await reader.PostAsJsonAsync("/api/sessions/v1",
            new { username = "reader", password = "reader-password", installId = "reader-phone" }, Cancel)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsync($"/api/libraries/v1/{id}/scan", null, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync($"/api/libraries/v1/{id}/scan", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.CreateClient().PostAsync($"/api/libraries/v1/{id}/scan", null, Cancel)).StatusCode);
    }

    // Polls until the library is idle with a scan that finished after the given time (the
    // Scan button answers before the scan runs).
    private static async Task<JsonElement> WaitForScanAsync(ServerFixture server, long id, long finishedAfter)
    {
        JsonElement status = default;
        bool done = false;
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        while (!done && DateTime.UtcNow < deadline)
        {
            status = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/libraries/v1/{id}/scan", Cancel)).RootElement.Clone();
            done = status.GetProperty("state").GetString() == "idle"
                && status.GetProperty("lastScan").ValueKind == JsonValueKind.Object
                && status.GetProperty("lastScan").GetProperty("finishedAt").GetInt64() > finishedAfter;
            if (!done)
            {
                await Task.Delay(50, Cancel);
            }
        }
        Assert.True(done, "The scan didn't finish in time.");
        return status;
    }

    private static string Query(ServerFixture server, string sql)
    {
        using Microsoft.Data.Sqlite.SqliteConnection connection = server.ConnectionManager.CreateConnection();
        using Microsoft.Data.Sqlite.SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancel)).RootElement.Clone();
    }
}

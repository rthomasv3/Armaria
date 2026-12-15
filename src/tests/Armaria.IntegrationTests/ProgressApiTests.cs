using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Xunit;

namespace Armaria.IntegrationTests;

// The progress endpoints through the real host: a
// reading session from first page to Start Over, the progress hint over a real WebSocket,
// and the error codes the web reader switches on.
public sealed class ProgressApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ReadFinishStartOverAndClear_ThroughTheApi()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        (HttpClient reader, CookieContainer jar) = await SignInReader(server);
        ImportedIds book = AddBook(server, AddLibrary(server), "a.epub");
        using ClientWebSocket socket = await Connect(server, jar);

        JsonElement untouched = await ReadJson(await reader.GetAsync($"/api/books/v1/{book.BookId}/progress", Cancel));
        Assert.Equal("unread", untouched.GetProperty("status").GetString());
        Assert.Equal(0, untouched.GetProperty("positions").GetArrayLength());

        JsonElement reading = await ReadJson(await reader.PutAsJsonAsync($"/api/books/v1/{book.BookId}/editions/{book.EditionId}/progress",
            new { fileId = book.FileId, resourceIndex = 1, progression = 0.5, anchorKind = "cfi", anchor = "epubcfi(/6/4!/4/2/1:0)" }, Cancel));
        Assert.Equal("in_progress", reading.GetProperty("status").GetString());
        Assert.True(reading.GetProperty("startedAt").GetInt64() > 0);
        JsonElement position = reading.GetProperty("positions")[0];
        Assert.Equal(200.0 / 300, position.GetProperty("totalProgression").GetDouble(), 6);
        Assert.Equal("cfi", position.GetProperty("anchorKind").GetString());
        Assert.Equal("Phone", position.GetProperty("device").GetString());

        JsonElement hint = JsonDocument.Parse(await Receive(socket, TimeSpan.FromSeconds(15))).RootElement;
        Assert.Equal("progress", hint.GetProperty("type").GetString());
        Assert.Equal(book.BookId, hint.GetProperty("bookIds")[0].GetInt64());
        // A place save's hint names the device it came from: this session's.
        long device = (await ReadJson(await reader.GetAsync("/api/sessions/v1/current", Cancel))).GetProperty("device").GetProperty("id").GetInt64();
        JsonElement devices = hint.GetProperty("devices").GetProperty(book.BookId.ToString());
        Assert.Equal((1, device), (devices.GetArrayLength(), devices[0].GetInt64()));

        JsonElement finished = await ReadJson(await reader.PutAsJsonAsync($"/api/books/v1/{book.BookId}/status", new { status = "finished" }, Cancel));
        Assert.Equal("finished", finished.GetProperty("status").GetString());
        Assert.True(finished.GetProperty("finishedAt").GetInt64() > 0);
        Assert.Equal(1, finished.GetProperty("positions")[0].GetProperty("resourceIndex").GetInt32());
        // A status change's hint names no device, so an open reader asks the server.
        JsonElement statusHint = JsonDocument.Parse(await Receive(socket, TimeSpan.FromSeconds(15))).RootElement;
        Assert.Equal(("progress", 0), (statusHint.GetProperty("type").GetString(), statusHint.GetProperty("devices").EnumerateObject().Count()));

        JsonElement again = await ReadJson(await reader.PostAsJsonAsync($"/api/books/v1/{book.BookId}/start-over", new { }, Cancel));
        Assert.Equal("in_progress", again.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, again.GetProperty("finishedAt").ValueKind);
        Assert.Equal(0, again.GetProperty("positions")[0].GetProperty("resourceIndex").GetInt32());
        Assert.Equal("none", again.GetProperty("positions")[0].GetProperty("anchorKind").GetString());

        JsonElement cleared = await ReadJson(await reader.PutAsJsonAsync($"/api/books/v1/{book.BookId}/status", new { status = "unread" }, Cancel));
        Assert.Equal("unread", cleared.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("startedAt").ValueKind);
        Assert.Equal(0, cleared.GetProperty("positions").GetArrayLength());
    }

    // Changes queued offline: the same calls with the device's
    // times; the server corrects them by the clock gap and applies most-recent-wins.
    [Fact]
    public async Task QueuedChanges_LandAtTheirCorrectedTime_AndStaleOnesAreRefused()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        (HttpClient reader, CookieContainer jar) = await SignInReader(server);
        ImportedIds book = AddBook(server, AddLibrary(server), "a.epub");
        using ClientWebSocket socket = await Connect(server, jar);
        string position = $"/api/books/v1/{book.BookId}/editions/{book.EditionId}/progress";
        string status = $"/api/books/v1/{book.BookId}/status";
        long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        const long hour = 3_600_000;
        // The phone's clock runs ten minutes fast.
        const long skew = 10 * 60_000;

        // Read an hour ago on the phone, sent now.
        long sent = Now() + skew;
        JsonElement queued = await ReadJson(await reader.PutAsJsonAsync(position,
            new { fileId = book.FileId, resourceIndex = 1, progression = 0.5, anchorKind = "none", at = sent - hour, sentAt = sent }, Cancel));
        long readAt = queued.GetProperty("positions")[0].GetProperty("readAt").GetInt64();
        Assert.InRange(readAt, Now() - hour - 5_000, Now() - hour + 1_000);
        JsonElement hint = JsonDocument.Parse(await Receive(socket, TimeSpan.FromSeconds(15))).RootElement;
        Assert.Equal(("progress", book.BookId), (hint.GetProperty("type").GetString(), hint.GetProperty("bookIds")[0].GetInt64()));

        // Reading since (an online write, stamped now) beats an older queued place.
        (await reader.PutAsJsonAsync(position, new { fileId = book.FileId, resourceIndex = 1, progression = 0.8, anchorKind = "none" }, Cancel)).EnsureSuccessStatusCode();
        sent = Now() + skew;
        await AssertProblem(await reader.PutAsJsonAsync(position,
            new { fileId = book.FileId, resourceIndex = 0, progression = 0.1, anchorKind = "none", at = sent - 30 * 60_000, sentAt = sent }, Cancel),
            HttpStatusCode.Conflict, "stale");
        JsonElement kept = await ReadJson(await reader.GetAsync($"/api/books/v1/{book.BookId}/progress", Cancel));
        Assert.Equal(0.8, kept.GetProperty("positions")[0].GetProperty("progression").GetDouble());

        // Mark as unread: anything queued from before it is refused; what came after applies.
        (await reader.PutAsJsonAsync(status, new { status = "unread" }, Cancel)).EnsureSuccessStatusCode();
        sent = Now() + skew;
        await AssertProblem(await reader.PutAsJsonAsync(status, new { status = "finished", at = sent - hour, sentAt = sent }, Cancel),
            HttpStatusCode.Conflict, "stale");
        await AssertProblem(await reader.PostAsJsonAsync($"/api/books/v1/{book.BookId}/start-over", new { at = sent - hour, sentAt = sent }, Cancel),
            HttpStatusCode.Conflict, "stale");
        await AssertProblem(await reader.PutAsJsonAsync(position,
            new { fileId = book.FileId, resourceIndex = 1, progression = 0.5, anchorKind = "none", at = sent - hour, sentAt = sent }, Cancel),
            HttpStatusCode.Conflict, "stale");
        await Task.Delay(5, Cancel);
        sent = Now() + skew;
        JsonElement after = await ReadJson(await reader.PutAsJsonAsync(status, new { status = "finished", at = sent, sentAt = sent }, Cancel));
        Assert.Equal("finished", after.GetProperty("status").GetString());

        // Both times or neither.
        await AssertProblem(await reader.PutAsJsonAsync(status, new { status = "finished", at = sent }, Cancel),
            HttpStatusCode.BadRequest, "invalid-time");
        await AssertProblem(await reader.PutAsJsonAsync(position,
            new { fileId = book.FileId, resourceIndex = 1, progression = 0.5, anchorKind = "none", at = sent + 1, sentAt = sent }, Cancel),
            HttpStatusCode.BadRequest, "invalid-time");
    }

    [Fact]
    public async Task Problems_HaveTheirCodes()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        (HttpClient reader, CookieContainer _) = await SignInReader(server);
        long library = AddLibrary(server);
        ImportedIds book = AddBook(server, library, "a.epub");
        ImportedIds other = AddBook(server, library, "other.epub");
        string progress = $"/api/books/v1/{book.BookId}/editions/{book.EditionId}/progress";

        await AssertProblem(await reader.PutAsJsonAsync(progress,
            new { fileId = book.FileId, resourceIndex = 0, progression = 0, anchorKind = "cfi", anchor = "not a cfi" }, Cancel),
            HttpStatusCode.BadRequest, "invalid-anchor");
        await AssertProblem(await reader.PutAsJsonAsync(progress,
            new { fileId = book.FileId, resourceIndex = 5, progression = 0, anchorKind = "none" }, Cancel),
            HttpStatusCode.BadRequest, "invalid-position");
        await AssertProblem(await reader.PutAsJsonAsync(progress,
            new { fileId = other.FileId, resourceIndex = 0, progression = 0, anchorKind = "none" }, Cancel),
            HttpStatusCode.BadRequest, "invalid-file");
        await AssertProblem(await reader.PutAsJsonAsync($"/api/books/v1/{book.BookId}/status", new { status = "in_progress" }, Cancel),
            HttpStatusCode.BadRequest, "invalid-status");
        await AssertProblem(await reader.PutAsJsonAsync(progress,
            new { fileId = book.FileId, resourceIndex = 0, progression = 0, anchorKind = "none", textLength = 0 }, Cancel),
            HttpStatusCode.BadRequest, "invalid-text-length");
        await AssertProblem(await reader.PutAsJsonAsync(progress,
            new { fileId = book.FileId, resourceIndex = 0, progression = 0, anchorKind = "none", readingSpeed = new { charsPerMinute = 1500 } }, Cancel),
            HttpStatusCode.BadRequest, "invalid-speed");
        await AssertProblem(await reader.PutAsJsonAsync($"/api/books/v1/{book.BookId}/files/{book.FileId}/resources", new { sizes = new[] { 10 } }, Cancel),
            HttpStatusCode.BadRequest, "not-sectioned");

        // A book that doesn't exist.
        await AssertProblem(await reader.GetAsync("/api/books/v1/999999/progress", Cancel), HttpStatusCode.NotFound, "not-found");
        await AssertProblem(await reader.PostAsJsonAsync("/api/books/v1/999999/start-over", new { }, Cancel),
            HttpStatusCode.NotFound, "not-found");
    }

    [Fact]
    public async Task MobiSections_AreStoredOnce_AndGiveItsTotal()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        (HttpClient reader, CookieContainer _) = await SignInReader(server);
        ImportedIds mobi = AddBook(server, AddLibrary(server), "a.mobi", FileFormat.Mobi);
        string resources = $"/api/books/v1/{mobi.BookId}/files/{mobi.FileId}/resources";

        HttpResponseMessage saved = await reader.PutAsJsonAsync(resources, new { sizes = new[] { 100, 300 } }, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await reader.PutAsJsonAsync(resources, new { sizes = new[] { 100, 300 } }, Cancel)).StatusCode);
        await AssertProblem(await reader.PutAsJsonAsync(resources, new { sizes = new[] { 400 } }, Cancel), HttpStatusCode.Conflict, "resources-differ");

        JsonElement reading = await ReadJson(await reader.PutAsJsonAsync($"/api/books/v1/{mobi.BookId}/editions/{mobi.EditionId}/progress",
            new { fileId = mobi.FileId, resourceIndex = 1, progression = 0, anchorKind = "cfi", anchor = "epubcfi(/6/4!/4/2)" }, Cancel));
        Assert.Equal(0.25, reading.GetProperty("positions")[0].GetProperty("totalProgression").GetDouble());
    }

    // The web reader's text length and speed come back as time left, for any device's
    // position (the server works it out), and the speed comes back for the reader.
    [Fact]
    public async Task ReadingTime_ComesBackAsMinutesLeft()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        (HttpClient reader, CookieContainer _) = await SignInReader(server);
        ImportedIds book = AddBook(server, AddLibrary(server), "a.epub");

        JsonElement before = await ReadJson(await reader.GetAsync($"/api/books/v1/{book.BookId}/progress", Cancel));
        Assert.Equal(JsonValueKind.Null, before.GetProperty("readingSpeed").ValueKind);

        JsonElement reading = await ReadJson(await reader.PutAsJsonAsync($"/api/books/v1/{book.BookId}/editions/{book.EditionId}/progress",
            new
            {
                fileId = book.FileId, resourceIndex = 1, progression = 0.5, anchorKind = "none",
                textLength = 300_000, readingSpeed = new { charsPerMinute = 2000.0, minutes = 10.0 },
            }, Cancel));
        Assert.Equal(2000, reading.GetProperty("readingSpeed").GetProperty("charsPerMinute").GetDouble());
        Assert.Equal(10, reading.GetProperty("readingSpeed").GetProperty("minutes").GetDouble());
        // A third of 300,000 characters at 2,000 a minute.
        Assert.Equal(50, reading.GetProperty("positions")[0].GetProperty("minutesLeft").GetDouble(), 6);

        JsonElement later = await ReadJson(await reader.GetAsync($"/api/books/v1/{book.BookId}/progress", Cancel));
        Assert.Equal(50, later.GetProperty("positions")[0].GetProperty("minutesLeft").GetDouble(), 6);
    }

    // Home's reading rows and the summaries' status follow what the reader does.
    [Fact]
    public async Task HomeRows_FollowReading()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        (HttpClient reader, CookieContainer _) = await SignInReader(server);
        long library = AddLibrary(server);
        ImportedIds first = AddBook(server, library, "first.epub", series: ("Saga", 1));
        ImportedIds second = AddBook(server, library, "second.epub", series: ("Saga", 2));

        (await reader.PutAsJsonAsync($"/api/books/v1/{first.BookId}/editions/{first.EditionId}/progress",
            new { fileId = first.FileId, resourceIndex = 1, progression = 0.5, anchorKind = "none" }, Cancel)).EnsureSuccessStatusCode();
        JsonElement reading = (await ReadJson(await reader.GetAsync("/api/books/v1/continue-reading", Cancel))).GetProperty("books");
        Assert.Equal(first.BookId, reading[0].GetProperty("id").GetInt64());
        Assert.Equal("in_progress", reading[0].GetProperty("status").GetString());
        Assert.Equal(200.0 / 300, reading[0].GetProperty("progress").GetDouble(), 6);
        Assert.Equal(0, (await ReadJson(await reader.GetAsync("/api/books/v1/next-in-series", Cancel))).GetProperty("books").GetArrayLength());

        (await reader.PutAsJsonAsync($"/api/books/v1/{first.BookId}/status", new { status = "finished" }, Cancel)).EnsureSuccessStatusCode();
        JsonElement next = (await ReadJson(await reader.GetAsync("/api/books/v1/next-in-series", Cancel))).GetProperty("books");
        JsonElement again = (await ReadJson(await reader.GetAsync("/api/books/v1/read-again?limit=5", Cancel))).GetProperty("books");
        Assert.Equal(second.BookId, Assert.Single(next.EnumerateArray()).GetProperty("id").GetInt64());
        Assert.Equal("unread", next[0].GetProperty("status").GetString());
        Assert.Equal(first.BookId, Assert.Single(again.EnumerateArray()).GetProperty("id").GetInt64());
        Assert.Equal(0, (await ReadJson(await reader.GetAsync("/api/books/v1/continue-reading", Cancel))).GetProperty("books").GetArrayLength());

        JsonElement listed = (await ReadJson(await reader.GetAsync($"/api/books/v1?sort=read&order=desc&libraryId={library}", Cancel))).GetProperty("books");
        Assert.Equal(new[] { first.BookId, second.BookId }, listed.EnumerateArray().Select(b => b.GetProperty("id").GetInt64()));
        await AssertProblem(await reader.GetAsync("/api/books/v1/read-again?limit=0", Cancel), HttpStatusCode.BadRequest, "invalid-query");
    }

    private static async Task<(HttpClient, CookieContainer)> SignInReader(ServerFixture server)
    {
        new UserRepository(server.ConnectionManager).Add(new UserData
        {
            Username = "reader",
            PasswordHash = new PasswordHasher(PasswordHasher.DefaultIterations).Hash("reader-password"),
            Role = UserRole.User,
        });
        CookieContainer jar = new CookieContainer();
        HttpClient reader = new HttpClient(new HttpClientHandler { CookieContainer = jar }) { BaseAddress = server.Client.BaseAddress };
        (await reader.PostAsJsonAsync("/api/sessions/v1",
            new { username = "reader", password = "reader-password", installId = "reader-phone", deviceName = "Phone" }, Cancel)).EnsureSuccessStatusCode();
        return (reader, jar);
    }

    private static async Task<ClientWebSocket> Connect(ServerFixture server, CookieContainer jar)
    {
        ClientWebSocket socket = new ClientWebSocket();
        socket.Options.Cookies = jar;
        await socket.ConnectAsync(new Uri(new Uri(server.Client.BaseAddress.ToString().Replace("http://", "ws://")), "/api/live/v1"), Cancel);
        return socket;
    }

    private static async Task<string> Receive(ClientWebSocket socket, TimeSpan wait)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(wait);
        byte[] buffer = new byte[8192];
        WebSocketReceiveResult received = await socket.ReceiveAsync(buffer, timeout.Token);
        return Encoding.UTF8.GetString(buffer, 0, received.Count);
    }

    // Straight into the database: no scan, so no scan or books hints.
    private static long AddLibrary(ServerFixture server)
    {
        return new LibraryRepository(server.ConnectionManager).Add(new LibraryData { Name = "Books", RootPath = Path.Combine(server.LibraryRoot, "Books"), Type = LibraryType.Books });
    }

    // An EPUB has resources of 100 and 200 bytes; a MOBI has none until it's opened.
    private static ImportedIds AddBook(ServerFixture server, long library, string path, FileFormat format = FileFormat.Epub,
        (string Name, double Position)? series = null)
    {
        ImportData data = new ImportData
        {
            Format = format,
            StoredFile = new StoredFileData { LibraryId = library, RelativePath = path, Sha256 = path, KoreaderMd5 = "m", SizeBytes = 10, ModifiedAt = 1 },
            Book = new BookData { Title = path, SortTitle = path },
            Edition = new EditionData { Name = "Standard", LookupState = LookupState.NoIsbn },
        };
        if (series != null)
        {
            data.Series.Add(new SeriesEntryData { Name = series.Value.Name, SortName = series.Value.Name, Position = series.Value.Position });
        }
        if (format == FileFormat.Epub)
        {
            data.Resources.Add(new StoredFileResourceData { ResourceIndex = 0, SizeBytes = 100 });
            data.Resources.Add(new StoredFileResourceData { ResourceIndex = 1, SizeBytes = 200 });
        }
        return new ImportRepository(server.ConnectionManager).Import(data);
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

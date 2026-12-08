using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Xunit;

namespace Armaria.IntegrationTests;

// KOReader's progress sync through the real host, sent the way KOReader sends it (headers
// and bodies shaped as recorded from KOReader on a Kobo; the hashes and IDs are made up).
public sealed class KoSyncApiTests
{
    private const string Pointer = "/body/DocFragment[2]/body/div/p[11]/text()[1].96";
    private const string Md5 = "5e2c1a9f0b7d4e3a8c6f1b2d9e0a7c45";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task HealthcheckAndRegistration_NeedNoSignIn_AndRegistrationIsRefused()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        HttpClient anyone = server.CreateClient(useCookies: false);

        HttpResponseMessage health = await anyone.GetAsync("/kosync/healthcheck", Cancel);
        Assert.Equal("OK", (await Json(health)).GetProperty("state").GetString());

        HttpResponseMessage register = await anyone.PostAsJsonAsync("/kosync/users/create",
            new { username = "new", password = "5f4dcc3b5aa765d61d8327deb882cf99" }, Cancel);
        JsonElement refused = await Json(register, HttpStatusCode.PaymentRequired);
        Assert.Equal(2005, refused.GetProperty("code").GetInt32());
        Assert.Contains("Settings → Devices", refused.GetProperty("message").GetString());

        HttpResponseMessage wrong = await Send(anyone, HttpMethod.Get, "/kosync/users/auth", null, ServerFixture.AdminUsername, "nope");
        Assert.Equal(2001, (await Json(wrong, HttpStatusCode.Unauthorized)).GetProperty("code").GetInt32());
    }

    [Fact]
    public async Task APush_ReadsBackExactly_AndShowsInTheApp()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        ImportedIds book = AddEpub(server);
        (HttpClient kobo, string key) = await EReader(server, "Kobo");

        HttpResponseMessage pushed = await Send(kobo, HttpMethod.Put, "/kosync/syncs/progress",
            Body(Md5, Pointer), ServerFixture.AdminUsername, key);
        JsonElement saved = await Json(pushed);
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Assert.Equal(Md5, saved.GetProperty("document").GetString());
        Assert.InRange(saved.GetProperty("timestamp").GetInt64(), now - 60, now + 1);

        JsonElement pulled = await Json(await Send(kobo, HttpMethod.Get, $"/kosync/syncs/progress/{Md5}", null, ServerFixture.AdminUsername, key));
        Assert.Equal(Pointer, pulled.GetProperty("progress").GetString());
        // Its own place, with its own model and id: KOReader recognises it and leaves it alone.
        Assert.Equal(("Kobo_storm", "0A1B2C3D4E5F40718293A4B5C6D7E8F9"),
            (pulled.GetProperty("device").GetString(), pulled.GetProperty("device_id").GetString()));
        Assert.Equal(JsonValueKind.Number, pulled.GetProperty("percentage").ValueKind);
        Assert.Equal(saved.GetProperty("timestamp").GetInt64(), pulled.GetProperty("timestamp").GetInt64());

        JsonElement progress = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1/{book.BookId}/progress", Cancel)).RootElement;
        JsonElement place = progress.GetProperty("positions")[0];
        Assert.Equal("in_progress", progress.GetProperty("status").GetString());
        // The book's file isn't really on disk here, so the app gets its chapter, unanchored.
        Assert.Equal(("none", 1, "Kobo"),
            (place.GetProperty("anchorKind").GetString(), place.GetProperty("resourceIndex").GetInt32(), place.GetProperty("device").GetString()));
    }

    // A real EPUB, scanned: KOReader's pointer reaches the web reader as a CFI landing on the
    // same text, and the web reader's CFI comes back to KOReader as the exact pointer.
    [Fact]
    public async Task ARealEpub_ConvertsBothWays()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string root = Path.Combine(server.LibraryRoot, "Books");
        Directory.CreateDirectory(Path.Combine(root, "Armaria", "Pointer Test Book"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "pointer-test.epub"),
            Path.Combine(root, "Armaria", "Pointer Test Book", "Pointer Test Book.epub"));
        HttpResponseMessage created = await server.Client.PostAsJsonAsync("/api/libraries/v1", new { name = "Books", rootPath = root, type = "books" }, Cancel);
        created.EnsureSuccessStatusCode();
        long libraryId = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Cancel)).RootElement.GetProperty("id").GetInt64();
        JsonElement book = await FirstBook(server, libraryId);
        long bookId = book.GetProperty("id").GetInt64();
        JsonElement edition = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1/{bookId}", Cancel)).RootElement.GetProperty("editions")[0];
        long editionId = edition.GetProperty("id").GetInt64();
        long fileId = edition.GetProperty("files")[0].GetProperty("id").GetInt64();
        string md5 = Scalar(server, "SELECT koreader_md5 FROM stored_file");
        (HttpClient kobo, string key) = await EReader(server, "Kobo");
        const string pointer = "/body/DocFragment[3]/body/p[2]/text()[4].6";

        await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/progress", Body(md5, pointer), ServerFixture.AdminUsername, key));

        JsonElement place = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1/{bookId}/progress", Cancel))
            .RootElement.GetProperty("positions")[0];
        Assert.Equal(("cfi", 2), (place.GetProperty("anchorKind").GetString(), place.GetProperty("resourceIndex").GetInt32()));
        string cfi = place.GetProperty("anchor").GetString();
        // The h1 is /2, so the second paragraph is /6; " then QZ11" follows its third element.
        Assert.Equal("epubcfi(/6/6!/4/6/7:6)", cfi);
        Assert.InRange(place.GetProperty("progression").GetDouble(), 0.05, 0.6);

        (await server.Client.PutAsJsonAsync($"/api/books/v1/{bookId}/editions/{editionId}/progress",
            new { fileId, resourceIndex = 2, progression = 0.3, anchorKind = "cfi", anchor = cfi }, Cancel)).EnsureSuccessStatusCode();
        JsonElement pulled = await Json(await Send(kobo, HttpMethod.Get, $"/kosync/syncs/progress/{md5}", null, ServerFixture.AdminUsername, key));
        Assert.Equal(pointer, pulled.GetProperty("progress").GetString());
    }

    // KOReader tells "nothing yet" by a missing percentage; anything but 200 is a sync error,
    // and a failed push is retried for weeks, so books Armaria doesn't have still "work".
    [Fact]
    public async Task UnknownBooks_Are200_AndStoreNothing()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        (HttpClient kobo, string key) = await EReader(server, "Kobo");
        const string unknown = "0123456789abcdef0123456789abcdef";

        HttpResponseMessage pull = await Send(kobo, HttpMethod.Get, $"/kosync/syncs/progress/{unknown}", null, ServerFixture.AdminUsername, key);
        Assert.Equal("{}", await Body200(pull));

        JsonElement saved = await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/progress", Body(unknown, Pointer), ServerFixture.AdminUsername, key));
        Assert.Equal(unknown, saved.GetProperty("document").GetString());
        Assert.Equal("{}", await Body200(await Send(kobo, HttpMethod.Get, $"/kosync/syncs/progress/{unknown}", null, ServerFixture.AdminUsername, key)));
    }

    // Checked as the reference server checks a push; served whatever the Accept and
    // Content-Type say.
    [Fact]
    public async Task Pushes_AreCheckedLikeTheReference_WhateverTheirHeaders()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        AddEpub(server);
        (HttpClient kobo, string key) = await EReader(server, "Kobo");
        string user = ServerFixture.AdminUsername;

        Assert.Equal(104, (await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/progress", "[1,2,3]", user, key),
            HttpStatusCode.BadRequest)).GetProperty("code").GetInt32());
        Assert.Equal(103, (await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/progress", "{nope", user, key),
            HttpStatusCode.BadRequest)).GetProperty("code").GetInt32());
        Assert.Equal(2004, (await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/progress", "{\"progress\":\"1\"}", user, key),
            HttpStatusCode.Forbidden)).GetProperty("code").GetInt32());
        Assert.Equal(2003, (await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/progress", $"{{\"document\":\"{Md5}\"}}", user, key),
            HttpStatusCode.Forbidden)).GetProperty("code").GetInt32());

        // Plain text, no vendor Accept, a percentage as a string: still a push.
        HttpRequestMessage plain = new HttpRequestMessage(HttpMethod.Put, "/kosync/syncs/progress")
        {
            Content = new StringContent(
                $"{{\"document\":\"{Md5}\",\"progress\":\"{Pointer}\",\"percentage\":\"0.2\",\"device\":\"Kobo_storm\"}}",
                Encoding.UTF8, "text/plain"),
        };
        plain.Headers.Add("x-auth-user", user);
        plain.Headers.Add("x-auth-key", key);
        await Json(await kobo.SendAsync(plain, Cancel));
        JsonElement pulled = await Json(await Send(kobo, HttpMethod.Get, $"/kosync/syncs/progress/{Md5}", null, user, key));
        Assert.Equal(Pointer, pulled.GetProperty("progress").GetString());
    }

    // Armaria's KOReader plugin: Finished, Mark as reading (un-finishing) and Reset reach the
    // app; the body is checked like a push; On hold, and unknown books, are 200 and change
    // nothing.
    [Fact]
    public async Task Statuses_FinishAndReset_TheBook()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        ImportedIds book = AddEpub(server);
        (HttpClient kobo, string key) = await EReader(server, "Kobo");
        string user = ServerFixture.AdminUsername;
        await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/progress", Body(Md5, Pointer), user, key));

        JsonElement saved = await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/status", Status(Md5, "complete"), user, key));
        Assert.Equal(Md5, saved.GetProperty("document").GetString());
        Assert.Equal("finished", await AppStatus(server, book));

        await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/status", Status(Md5, "abandoned"), user, key));
        await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/status", Status("0123456789abcdef0123456789abcdef", "new"), user, key));
        Assert.Equal("finished", await AppStatus(server, book));

        await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/status", Status(Md5, "reading"), user, key));
        Assert.Equal("in_progress", await AppStatus(server, book));

        await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/status", Status(Md5, "new"), user, key));
        Assert.Equal("unread", await AppStatus(server, book));
        Assert.Equal("{}", await Body200(await Send(kobo, HttpMethod.Get, $"/kosync/syncs/progress/{Md5}", null, user, key)));

        Assert.Equal(2004, (await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/status", "{\"status\":\"new\"}", user, key),
            HttpStatusCode.Forbidden)).GetProperty("code").GetInt32());
        Assert.Equal(2003, (await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/status", $"{{\"document\":\"{Md5}\"}}", user, key),
            HttpStatusCode.Forbidden)).GetProperty("code").GetInt32());
        Assert.Equal(104, (await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/status", "[1]", user, key),
            HttpStatusCode.BadRequest)).GetProperty("code").GetInt32());
        Assert.Equal(2001, (await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/status", Status(Md5, "complete"), user, "nope"),
            HttpStatusCode.Unauthorized)).GetProperty("code").GetInt32());
        Assert.Equal("unread", await AppStatus(server, book));
    }

    // The phone reads on; the Kobo, woken at its old spot, pushes that spot again: no reading.
    // It pulls the phone's chapter, and its echo of it is no reading either.
    [Fact]
    public async Task RepeatedAndEchoedStrings_ChangeNothing()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        ImportedIds book = AddEpub(server);
        (HttpClient kobo, string key) = await EReader(server, "Kobo");
        string user = ServerFixture.AdminUsername;
        await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/progress", Body(Md5, Pointer), user, key));

        HttpResponseMessage phone = await server.Client.PutAsJsonAsync($"/api/books/v1/{book.BookId}/editions/{book.EditionId}/progress",
            new { fileId = book.FileId, resourceIndex = 2, progression = 0.5, anchorKind = "cfi", anchor = "epubcfi(/6/6!/4/2/1:0)" }, Cancel);
        phone.EnsureSuccessStatusCode();
        await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/progress", Body(Md5, Pointer), user, key));
        Assert.Equal(2, await PlaceIndex(server, book));

        JsonElement pulled = await Json(await Send(kobo, HttpMethod.Get, $"/kosync/syncs/progress/{Md5}", null, user, key));
        Assert.Equal("/body/DocFragment[3].0", pulled.GetProperty("progress").GetString());
        await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/progress", Body(Md5, "/body/DocFragment[3].0"), user, key));
        JsonElement place = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1/{book.BookId}/progress", Cancel))
            .RootElement.GetProperty("positions")[0];
        Assert.Equal("cfi", place.GetProperty("anchorKind").GetString());
    }

    // Each user's e-reader reaches only their own reading.
    [Fact]
    public async Task AnotherUsersReading_NeverReachesThem()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        AddEpub(server);
        (HttpClient kobo, string key) = await EReader(server, "Kobo");
        (await server.Client.PostAsJsonAsync("/api/users/v1", new { username = "reader", password = "reader-password", role = "user" }, Cancel))
            .EnsureSuccessStatusCode();
        HttpClient readerApp = server.CreateClient();
        (await readerApp.PostAsJsonAsync("/api/sessions/v1",
            new { username = "reader", password = "reader-password", installId = "r", deviceName = "Phone" }, Cancel)).EnsureSuccessStatusCode();
        (HttpClient theirs, string theirKey) = await EReader(server, "Their Kobo", readerApp);

        await Json(await Send(kobo, HttpMethod.Put, "/kosync/syncs/progress", Body(Md5, Pointer), ServerFixture.AdminUsername, key));

        Assert.Equal("{}", await Body200(await Send(theirs, HttpMethod.Get, $"/kosync/syncs/progress/{Md5}", null, "reader", theirKey)));
    }

    private static async Task<JsonElement> FirstBook(ServerFixture server, long libraryId)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            JsonElement books = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1?libraryId={libraryId}", Cancel))
                .RootElement.GetProperty("books").Clone();
            if (books.GetArrayLength() > 0)
            {
                return books[0];
            }
            Assert.True(DateTime.UtcNow < deadline, "The scan didn't finish in time.");
            await Task.Delay(50, Cancel);
        }
    }

    private static string Scalar(ServerFixture server, string sql)
    {
        using Microsoft.Data.Sqlite.SqliteConnection connection = server.ConnectionManager.CreateConnection();
        using Microsoft.Data.Sqlite.SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar()?.ToString();
    }

    private static ImportedIds AddEpub(ServerFixture server)
    {
        long library = new LibraryRepository(server.ConnectionManager).Add(new LibraryData { Name = "Books", RootPath = server.LibraryRoot, Type = LibraryType.Books });
        ImportData data = new ImportData
        {
            Format = FileFormat.Epub,
            StoredFile = new StoredFileData { LibraryId = library, RelativePath = "Return.epub", Sha256 = "s", KoreaderMd5 = Md5, SizeBytes = 23, ModifiedAt = 1 },
            Book = new BookData { Title = "The Return of the King", SortTitle = "Return of the King" },
            Edition = new EditionData { Name = "Standard", LookupState = LookupState.NoIsbn },
        };
        for (int i = 0; i < 4; i++)
        {
            data.Resources.Add(new StoredFileResourceData { ResourceIndex = i, SizeBytes = 100 });
        }
        return new ImportRepository(server.ConnectionManager).Import(data);
    }

    // A client with no cookies and an e-reader's x-auth-key (the md5 of its password).
    private static async Task<(HttpClient, string)> EReader(ServerFixture server, string name, HttpClient app = null)
    {
        HttpResponseMessage added = await (app ?? server.Client).PostAsJsonAsync("/api/devices/v1/ereaders", new { name }, Cancel);
        string password = JsonDocument.Parse(await added.Content.ReadAsStringAsync(Cancel)).RootElement.GetProperty("password").GetString();
        return (server.CreateClient(useCookies: false), Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(password))));
    }

    private static string Body(string document, string progress)
    {
        return JsonSerializer.Serialize(new Push { document = document, progress = progress, percentage = 0.0188, device = "Kobo_storm", device_id = "0A1B2C3D4E5F40718293A4B5C6D7E8F9" });
    }

    private static string Status(string document, string status)
    {
        return JsonSerializer.Serialize(new StatusBody { document = document, status = status });
    }

    private static async Task<string> AppStatus(ServerFixture server, ImportedIds book)
    {
        string text = await server.Client.GetStringAsync($"/api/books/v1/{book.BookId}/progress", Cancel);
        return JsonDocument.Parse(text).RootElement.GetProperty("status").GetString();
    }

    // KOReader's request: the vendor Accept, JSON, x-auth-user and x-auth-key.
    private static Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string url, string body, string user, string key)
    {
        HttpRequestMessage request = new HttpRequestMessage(method, url);
        request.Headers.Add("Accept", "application/vnd.koreader.v1+json");
        request.Headers.Add("x-auth-user", user);
        request.Headers.Add("x-auth-key", key);
        if (body != null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }
        return client.SendAsync(request, Cancel);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        string text = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(response.StatusCode == status, $"{(int)response.StatusCode} {text}");
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    private static async Task<string> Body200(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(Cancel);
    }

    private static async Task<int> PlaceIndex(ServerFixture server, ImportedIds book)
    {
        JsonElement progress = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1/{book.BookId}/progress", Cancel)).RootElement;
        return progress.GetProperty("positions")[0].GetProperty("resourceIndex").GetInt32();
    }

    private sealed class Push
    {
        public string document { get; set; }
        public string progress { get; set; }
        public double percentage { get; set; }
        public string device { get; set; }
        public string device_id { get; set; }
    }

    private sealed class StatusBody
    {
        public string document { get; set; }
        public string status { get; set; }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using SkiaSharp;
using Xunit;

namespace Armaria.IntegrationTests;

// Two users on one server, through every user-facing endpoint: another user's private
// editions never show (not in lists, counts, names, search or Home's rows, and 404 by id),
// and nobody's reading (progress, status, bookmarks, hints) reaches anyone else. Admins see
// the same as anyone. Real files are scanned, then the "secret" books are made private
// straight in the database (only uploads will do that).
public sealed class TwoUserVisibilityTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // Every name that belongs only to the admin's private books. None may appear anywhere
    // in what the reader is sent.
    private static readonly string[] Secrets = { "Zanzibar", "Quill Hidden", "Hidden Saga", "Horror", "hush-hush", "Hidden Comic" };

    [Fact]
    public async Task Lists_CountsNamesAndSearch_LeaveOutAnotherUsersPrivateBooks()
    {
        using ServerFixture server = new ServerFixture();
        Scenario s = await Scenario.BuildAsync(server);

        List<string> urls = new List<string>
        {
            "/api/libraries/v1",
            $"/api/books/v1?libraryId={s.BooksLibrary}",
            $"/api/books/v1?libraryId={s.ComicsLibrary}",
            "/api/books/v1",
            "/api/books/v1?q=Zanzibar",
            "/api/books/v1?genre=Horror",
            "/api/books/v1?tag=hush-hush",
            $"/api/books/v1?ids={string.Join(",", s.SecretBooks)}",
            $"/api/books/v1?libraryId={s.BooksLibrary}&sort=author",
            $"/api/books/v1?libraryId={s.BooksLibrary}&sort=series",
            $"/api/books/v1/groups?libraryId={s.BooksLibrary}&group=author",
            $"/api/books/v1/groups?libraryId={s.BooksLibrary}&group=series",
            $"/api/books/v1/groups?libraryId={s.BooksLibrary}&group=genre",
            $"/api/books/v1/groups?libraryId={s.ComicsLibrary}&group=series",
            $"/api/libraries/v1/{s.BooksLibrary}/facets",
            $"/api/libraries/v1/{s.ComicsLibrary}/facets",
            $"/api/libraries/v1/{s.ComicsLibrary}/series",
            $"/api/libraries/v1/{s.ComicsLibrary}/series?q=Hidden",
            "/api/books/v1/discover?limit=100",
            "/api/books/v1/continue-reading?limit=100",
            "/api/books/v1/next-in-series?limit=100",
            "/api/books/v1/read-again?limit=100",
            $"/api/authors/v1/{s.OpenAuthor}",
            $"/api/series/v1/{s.OpenSeries}",
            $"/api/books/v1/{s.OpenBook}",
        };
        foreach (string q in new[] { "Zanzibar", "Quill", "Hidden", "Horror", "hush" })
        {
            urls.Add($"/api/search/v1?q={q}");
        }

        foreach (string url in urls)
        {
            HttpResponseMessage response = await s.Reader.GetAsync(url, Cancel);
            string body = await response.Content.ReadAsStringAsync(Cancel);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{url}: {(int)response.StatusCode} {body}");
            foreach (string secret in Secrets)
            {
                Assert.False(body.Contains(secret, StringComparison.OrdinalIgnoreCase), $"{url} mentions \"{secret}\": {body}");
            }
        }

        // The admin, who owns them, sees each name in the same places (so the checks above
        // are looking for things that are really there).
        foreach ((string url, string name) in new[]
        {
            ($"/api/books/v1?libraryId={s.BooksLibrary}", "Zanzibar"),
            ("/api/search/v1?q=Zanzibar", "Zanzibar"),
            ("/api/search/v1?q=Quill", "Quill Hidden"),
            ($"/api/books/v1/groups?libraryId={s.BooksLibrary}&group=series", "Hidden Saga"),
            ($"/api/libraries/v1/{s.BooksLibrary}/facets", "Horror"),
            ($"/api/libraries/v1/{s.BooksLibrary}/facets", "hush-hush"),
            ($"/api/libraries/v1/{s.ComicsLibrary}/series", "Hidden Comic"),
        })
        {
            string body = await s.Admin.GetStringAsync(url, Cancel);
            Assert.True(body.Contains(name), $"{url} as the owner has no \"{name}\": {body}");
        }

        JsonElement libraries = await GetJson(s.Reader, "/api/libraries/v1");
        Assert.Equal(1, BookCount(libraries, s.BooksLibrary));
        Assert.Equal(1, BookCount(libraries, s.ComicsLibrary));
        JsonElement mine = await GetJson(s.Admin, "/api/libraries/v1");
        Assert.Equal(2, BookCount(mine, s.BooksLibrary));
        Assert.Equal(3, BookCount(mine, s.ComicsLibrary));
        Assert.Equal(1, (await GetJson(s.Reader, $"/api/books/v1?libraryId={s.BooksLibrary}")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task EverythingById_IsNotFound_ToAnyoneElse()
    {
        using ServerFixture server = new ServerFixture();
        Scenario s = await Scenario.BuildAsync(server);
        long book = s.SecretBook;
        long edition = s.EditionOf(book);
        long file = s.FileOf(book);
        long comic = s.SecretComic;
        long comicFile = s.FileOf(comic);

        List<(string Url, HttpResponseMessage Response)> answers = new List<(string, HttpResponseMessage)>
        {
            ($"GET book", await s.Reader.GetAsync($"/api/books/v1/{book}", Cancel)),
            ($"GET download", await s.Reader.GetAsync($"/api/books/v1/{book}/files/{file}/download", Cancel)),
            ($"GET comic pages", await s.Reader.GetAsync($"/api/books/v1/{comic}/files/{comicFile}/pages", Cancel)),
            ($"GET comic page", await s.Reader.GetAsync($"/api/books/v1/{comic}/files/{comicFile}/pages/0", Cancel)),
            ($"GET progress", await s.Reader.GetAsync($"/api/books/v1/{book}/progress", Cancel)),
            ($"PUT position", await s.Reader.PutAsJsonAsync($"/api/books/v1/{book}/editions/{edition}/progress",
                new { fileId = file, resourceIndex = 0, progression = 0.5, anchorKind = "none" }, Cancel)),
            ($"PUT status", await s.Reader.PutAsJsonAsync($"/api/books/v1/{book}/status", new { status = "finished" }, Cancel)),
            ($"POST start-over", await s.Reader.PostAsJsonAsync($"/api/books/v1/{book}/start-over", new { }, Cancel)),
            ($"PUT resources", await s.Reader.PutAsJsonAsync($"/api/books/v1/{book}/files/{file}/resources", new { sizes = new[] { 100L } }, Cancel)),
            ($"GET bookmarks", await s.Reader.GetAsync($"/api/books/v1/{book}/files/{file}/bookmarks", Cancel)),
            ($"POST bookmark", await s.Reader.PostAsJsonAsync($"/api/books/v1/{book}/files/{file}/bookmarks",
                new { resourceIndex = 0, progression = 0.5, anchorKind = "none" }, Cancel)),
            ($"GET covers", await s.Reader.GetAsync($"/api/books/v1/{book}/editions/{edition}/covers", Cancel)),
            ($"GET author", await s.Reader.GetAsync($"/api/authors/v1/{s.SecretAuthor}", Cancel)),
            ($"GET series", await s.Reader.GetAsync($"/api/series/v1/{s.SecretSeries}", Cancel)),
            ($"GET comic series", await s.Reader.GetAsync($"/api/series/v1/{s.SecretComicSeries}", Cancel)),
            ($"PUT comic direction", await s.Reader.PutAsJsonAsync($"/api/series/v1/{s.SecretComicSeries}/editions/{s.SecretComicSeriesEdition}",
                new { readingDirection = "rtl" }, Cancel)),
        };

        foreach ((string what, HttpResponseMessage response) in answers)
        {
            string body = await response.Content.ReadAsStringAsync(Cancel);
            Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{what}: {(int)response.StatusCode} {body}");
            foreach (string secret in Secrets)
            {
                Assert.False(body.Contains(secret, StringComparison.OrdinalIgnoreCase), $"{what} mentions \"{secret}\": {body}");
            }
        }

        // Nothing the reader tried was written.
        Assert.Equal(0L, s.Count("SELECT COUNT(*) FROM progress WHERE user_id = @reader"));
        Assert.Equal(0L, s.Count("SELECT COUNT(*) FROM reading_status WHERE user_id = @reader"));
        Assert.Equal(0L, s.Count("SELECT COUNT(*) FROM bookmark WHERE user_id = @reader"));

        // The owner can open all of it.
        Assert.Equal(HttpStatusCode.OK, (await s.Admin.GetAsync($"/api/books/v1/{book}/files/{file}/download", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await s.Admin.GetAsync($"/api/books/v1/{comic}/files/{comicFile}/pages/0", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await s.Admin.GetAsync($"/api/series/v1/{s.SecretSeries}", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await s.Admin.GetAsync($"/api/authors/v1/{s.SecretAuthor}", Cancel)).StatusCode);
    }

    [Fact]
    public async Task Reading_StaysWithTheReader()
    {
        using ServerFixture server = new ServerFixture();
        Scenario s = await Scenario.BuildAsync(server);
        long book = s.OpenBook;
        long file = s.FileOf(book);
        string bookmarks = $"/api/books/v1/{book}/files/{file}/bookmarks";

        // The admin reads the shared book, bookmarks it and finishes it.
        (await s.Admin.PutAsJsonAsync($"/api/books/v1/{book}/editions/{s.EditionOf(book)}/progress",
            new { fileId = file, resourceIndex = 0, progression = 0.5, anchorKind = "none" }, Cancel)).EnsureSuccessStatusCode();
        HttpResponseMessage marked = await s.Admin.PostAsJsonAsync(bookmarks, new { resourceIndex = 0, progression = 0.5, anchorKind = "none" }, Cancel);
        long bookmark = (await ReadJson(marked)).GetProperty("id").GetInt64();
        (await s.Admin.PutAsJsonAsync($"/api/books/v1/{book}/status", new { status = "finished" }, Cancel)).EnsureSuccessStatusCode();

        // The reader sees the same book untouched.
        JsonElement progress = await GetJson(s.Reader, $"/api/books/v1/{book}/progress");
        Assert.Equal("unread", progress.GetProperty("status").GetString());
        Assert.Equal(0, progress.GetProperty("positions").GetArrayLength());
        Assert.Equal(0, (await GetJson(s.Reader, bookmarks)).GetProperty("bookmarks").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.DeleteAsync($"{bookmarks}/{bookmark}", Cancel)).StatusCode);
        Assert.Equal(1, (await GetJson(s.Admin, bookmarks)).GetProperty("bookmarks").GetArrayLength());
        foreach (string row in new[] { "continue-reading", "next-in-series", "read-again" })
        {
            Assert.Equal(0, (await GetJson(s.Reader, $"/api/books/v1/{row}?limit=100")).GetProperty("books").GetArrayLength());
        }
        JsonElement card = (await GetJson(s.Reader, $"/api/books/v1?ids={book}")).GetProperty("books")[0];
        Assert.Equal("unread", card.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, card.GetProperty("progress").ValueKind);
        Assert.Equal("finished", (await GetJson(s.Admin, $"/api/books/v1?ids={book}")).GetProperty("books")[0].GetProperty("status").GetString());
        Assert.Equal(1, (await GetJson(s.Admin, "/api/books/v1/read-again?limit=100")).GetProperty("books").GetArrayLength());
    }

    [Fact]
    public async Task ProgressHints_OnlyReachTheirOwnUser()
    {
        using ServerFixture server = new ServerFixture();
        Scenario s = await Scenario.BuildAsync(server);
        using ClientWebSocket socket = new ClientWebSocket();
        socket.Options.Cookies = s.ReaderCookies;
        await socket.ConnectAsync(new Uri(new Uri(server.Client.BaseAddress.ToString().Replace("http://", "ws://")), "/api/live/v1"), Cancel);
        long book = s.OpenBook;
        long comic = s.OpenComic;

        // The admin reads first; the reader's own read lands in the same ~2 s batch or the next.
        (await s.Admin.PutAsJsonAsync($"/api/books/v1/{book}/editions/{s.EditionOf(book)}/progress",
            new { fileId = s.FileOf(book), resourceIndex = 0, progression = 0.5, anchorKind = "none" }, Cancel)).EnsureSuccessStatusCode();
        (await s.Reader.PutAsJsonAsync($"/api/books/v1/{comic}/editions/{s.EditionOf(comic)}/progress",
            new { fileId = s.FileOf(comic), resourceIndex = 1, progression = 0, anchorKind = "none" }, Cancel)).EnsureSuccessStatusCode();

        JsonElement hint = default;
        bool progress = false;
        while (!progress)
        {
            hint = JsonDocument.Parse(await Receive(socket)).RootElement;
            progress = hint.GetProperty("type").GetString() == "progress";
        }
        Assert.Equal(new[] { comic }, hint.GetProperty("bookIds").EnumerateArray().Select(id => id.GetInt64()));
    }

    [Fact]
    public async Task Admins_DontSeeAnotherUsersPrivateBooksEither()
    {
        using ServerFixture server = new ServerFixture();
        Scenario s = await Scenario.BuildAsync(server);
        long diary = s.BookTitled("Open Book");
        s.Execute("UPDATE edition SET private_to_user_id = @reader WHERE book_id = @book", diary);

        Assert.Equal(HttpStatusCode.NotFound, (await s.Admin.GetAsync($"/api/books/v1/{diary}", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await s.Reader.GetAsync($"/api/books/v1/{diary}", Cancel)).StatusCode);
        string adminList = await s.Admin.GetStringAsync($"/api/books/v1?libraryId={s.BooksLibrary}", Cancel);
        Assert.DoesNotContain("Open Book", adminList);
        string adminSearch = await s.Admin.GetStringAsync("/api/search/v1?q=Ada", Cancel);
        Assert.DoesNotContain("Ada Open", adminSearch);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Admin.GetAsync($"/api/authors/v1/{s.OpenAuthor}", Cancel)).StatusCode);
    }

    private static int BookCount(JsonElement libraries, long id)
    {
        return libraries.GetProperty("libraries").EnumerateArray().First(l => l.GetProperty("id").GetInt64() == id).GetProperty("bookCount").GetInt32();
    }

    private static async Task<JsonElement> GetJson(HttpClient client, string url)
    {
        return await ReadJson(await client.GetAsync(url, Cancel));
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response)
    {
        string body = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static async Task<string> Receive(ClientWebSocket socket)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        byte[] buffer = new byte[4096];
        WebSocketReceiveResult received = await socket.ReceiveAsync(buffer, timeout.Token);
        return Encoding.UTF8.GetString(buffer, 0, received.Count);
    }

    // Two libraries scanned from real files: in Books, "Open Book" (shared) and "Zanzibar
    // Secret" (by Quill Hidden, Hidden Saga #1, Horror, tagged hush-hush); in Comics, "Open
    // Comic" v01 (shared) and "Hidden Comic" v01-v02. Everything secret is made private to the
    // admin; the reader is a plain user.
    private sealed class Scenario
    {
        public HttpClient Admin { get; private set; }
        public HttpClient Reader { get; private set; }
        public CookieContainer ReaderCookies { get; private set; }
        public long AdminId { get; private set; }
        public long ReaderId { get; private set; }
        public long BooksLibrary { get; private set; }
        public long ComicsLibrary { get; private set; }
        public long OpenBook => BookTitled("Open Book");
        public long SecretBook => BookTitled("Zanzibar Secret");
        public long OpenComic => ComicIn("Open Comic").First();
        public long SecretComic => ComicIn("Hidden Comic").First();
        public long[] SecretBooks => new[] { SecretBook }.Concat(ComicIn("Hidden Comic")).ToArray();
        public long OpenAuthor => Id("SELECT id FROM person WHERE name = 'Ada Open'");
        public long SecretAuthor => Id("SELECT id FROM person WHERE name = 'Quill Hidden'");
        public long OpenSeries => Id("SELECT id FROM series WHERE name = 'Open Saga'");
        public long SecretSeries => Id("SELECT id FROM series WHERE name = 'Hidden Saga'");
        public long SecretComicSeries => Id("SELECT id FROM series WHERE name = 'Hidden Comic'");
        public long SecretComicSeriesEdition => Id($"SELECT id FROM series_edition WHERE series_id = {SecretComicSeries}");

        private ServerFixture _server;

        public static async Task<Scenario> BuildAsync(ServerFixture server)
        {
            Scenario s = new Scenario { _server = server, Admin = server.Client };
            (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
            string books = Path.Combine(server.LibraryRoot, "Books");
            WriteEpub(Path.Combine(books, "Ada Open", "Open Book", "Open Book.epub"), "Open Book", "Ada Open", "Open Saga", "Fantasy", "everyday");
            WriteEpub(Path.Combine(books, "Quill Hidden", "Zanzibar Secret", "Zanzibar Secret.epub"), "Zanzibar Secret", "Quill Hidden", "Hidden Saga",
                "Horror", "hush-hush");
            string comics = Path.Combine(server.LibraryRoot, "Comics");
            foreach (string path in new[] { "Open Comic/Open Comic v01.cbz", "Hidden Comic/Hidden Comic v01.cbz", "Hidden Comic/Hidden Comic v02.cbz" })
            {
                WriteCbz(Path.Combine(comics, path));
            }
            s.BooksLibrary = await AddLibraryAsync(server, "Books", books, "books");
            s.ComicsLibrary = await AddLibraryAsync(server, "Comics", comics, "comics");

            UserRepository users = new UserRepository(server.ConnectionManager);
            s.AdminId = users.GetByUsername(ServerFixture.AdminUsername).Id;
            s.ReaderId = users.Add(new UserData
            {
                Username = "reader",
                PasswordHash = new PasswordHasher(PasswordHasher.DefaultIterations).Hash("reader-password"),
                Role = UserRole.User,
            });
            s.ReaderCookies = new CookieContainer();
            s.Reader = new HttpClient(new HttpClientHandler { CookieContainer = s.ReaderCookies }) { BaseAddress = server.Client.BaseAddress };
            (await s.Reader.PostAsJsonAsync("/api/sessions/v1",
                new { username = "reader", password = "reader-password", installId = "reader-phone", deviceName = "Phone" }, Cancel)).EnsureSuccessStatusCode();

            foreach (long book in s.SecretBooks)
            {
                s.Execute("UPDATE edition SET private_to_user_id = @admin WHERE book_id = @book", book);
            }
            return s;
        }

        public long BookTitled(string title)
        {
            return Id($"SELECT id FROM book WHERE title = '{title}'");
        }

        public long EditionOf(long book)
        {
            return Id($"SELECT id FROM edition WHERE book_id = {book}");
        }

        public long FileOf(long book)
        {
            return Id($"SELECT f.id FROM file f JOIN edition e ON e.id = f.edition_id WHERE e.book_id = {book}");
        }

        public long Count(string sql)
        {
            using SqliteConnection connection = _server.ConnectionManager.CreateConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            command.Parameters.AddWithValue("@reader", ReaderId);
            return (long)command.ExecuteScalar();
        }

        public void Execute(string sql, long book)
        {
            using SqliteConnection connection = _server.ConnectionManager.CreateConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            command.Parameters.AddWithValue("@admin", AdminId);
            command.Parameters.AddWithValue("@reader", ReaderId);
            command.Parameters.AddWithValue("@book", book);
            Assert.True(command.ExecuteNonQuery() > 0, sql);
        }

        private long[] ComicIn(string series)
        {
            using SqliteConnection connection = _server.ConnectionManager.CreateConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = @"
                SELECT b.id FROM book b
                JOIN series_edition se ON se.id = b.series_edition_id
                JOIN series s ON s.id = se.series_id
                WHERE s.name = @name ORDER BY b.volume_number";
            command.Parameters.AddWithValue("@name", series);
            List<long> ids = new List<long>();
            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                ids.Add(reader.GetInt64(0));
            }
            Assert.NotEmpty(ids);
            return ids.ToArray();
        }

        private long Id(string sql)
        {
            using SqliteConnection connection = _server.ConnectionManager.CreateConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            object id = command.ExecuteScalar();
            Assert.True(id is long, $"Nothing for: {sql}");
            return (long)id;
        }

        private static async Task<long> AddLibraryAsync(ServerFixture server, string name, string root, string type)
        {
            HttpResponseMessage created = await server.Client.PostAsJsonAsync("/api/libraries/v1", new { name, rootPath = root, type }, Cancel);
            long id = (await ReadJson(created)).GetProperty("id").GetInt64();
            DateTime deadline = DateTime.UtcNow.AddSeconds(30);
            bool done = false;
            while (!done && DateTime.UtcNow < deadline)
            {
                JsonElement status = await GetJson(server.Client, $"/api/libraries/v1/{id}/scan");
                done = status.GetProperty("state").GetString() == "idle" && status.GetProperty("lastScan").ValueKind == JsonValueKind.Object;
                if (!done)
                {
                    await Task.Delay(50, Cancel);
                }
            }
            Assert.True(done, $"The {name} scan didn't finish in time.");
            return id;
        }

        private static void WriteEpub(string path, string title, string author, string series, string genre, string tag)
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

        private static void Add(ZipArchive zip, string name, string content)
        {
            using StreamWriter writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(content);
        }
    }
}

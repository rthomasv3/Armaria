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

// Two users on one server: nobody's reading (progress, status, bookmarks, hints) reaches
// anyone else. Real files are scanned.
public sealed class TwoUserVisibilityTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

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

    // Two libraries scanned from real files: in Books, "Open Book"; in Comics, "Open Comic"
    // v01. The admin, and a reader who is a plain user.
    private sealed class Scenario
    {
        public HttpClient Admin { get; private set; }
        public HttpClient Reader { get; private set; }
        public CookieContainer ReaderCookies { get; private set; }
        public long OpenBook => Id("SELECT id FROM book WHERE title = 'Open Book'");
        public long OpenComic => Id("SELECT id FROM book WHERE title LIKE 'Open Comic%'");

        private ServerFixture _server;

        public static async Task<Scenario> BuildAsync(ServerFixture server)
        {
            Scenario s = new Scenario { _server = server, Admin = server.Client };
            (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
            string books = Path.Combine(server.LibraryRoot, "Books");
            TestLibraryFiles.WriteEpub(Path.Combine(books, "Ada Open", "Open Book", "Open Book.epub"), "Open Book", "Ada Open", "Open Saga", "Fantasy", "everyday");
            string comics = Path.Combine(server.LibraryRoot, "Comics");
            TestLibraryFiles.WriteCbz(Path.Combine(comics, "Open Comic/Open Comic v01.cbz"));
            await TestLibraryFiles.AddLibraryAsync(server, "Books", books, "books");
            await TestLibraryFiles.AddLibraryAsync(server, "Comics", comics, "comics");

            new UserRepository(server.ConnectionManager).Add(new UserData
            {
                Username = "reader",
                PasswordHash = new PasswordHasher(PasswordHasher.DefaultIterations).Hash("reader-password"),
                Role = UserRole.User,
            });
            s.ReaderCookies = new CookieContainer();
            s.Reader = new HttpClient(new HttpClientHandler { CookieContainer = s.ReaderCookies }) { BaseAddress = server.Client.BaseAddress };
            (await s.Reader.PostAsJsonAsync("/api/sessions/v1",
                new { username = "reader", password = "reader-password", installId = "reader-phone", deviceName = "Phone" }, Cancel)).EnsureSuccessStatusCode();
            return s;
        }

        public long EditionOf(long book)
        {
            return Id($"SELECT id FROM edition WHERE book_id = {book}");
        }

        public long FileOf(long book)
        {
            return Id($"SELECT f.id FROM file f JOIN edition e ON e.id = f.edition_id WHERE e.book_id = {book}");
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
    }
}

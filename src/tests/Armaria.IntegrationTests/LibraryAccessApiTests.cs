using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Armaria.IntegrationTests;

// Which libraries a user sees, through the API: an admin sets it on the user, and a library
// the user can't see then doesn't exist for them. Every list, count, name, search and Home
// row leaves out what's in it; everything in it answers "not found" by id, in the app, in
// the e-reader catalog and in KOReader sync; and nothing about it reaches their open app.
// Real files are scanned into four libraries, two of them out of the reader's sight.
public sealed class LibraryAccessApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // Every name that belongs only to the libraries the reader can't see. None may appear
    // anywhere in what the reader is sent.
    private static readonly string[] Secrets =
    {
        "Zanzibar", "Quill Hidden", "Hidden Saga", "Horror", "hush-hush", "Hidden Comic", "Nocturne",
    };

    [Fact]
    public async Task Lists_CountsNamesAndSearch_LeaveOutLibrariesTheUserCantSee()
    {
        using ServerFixture server = new ServerFixture();
        Scenario s = await Scenario.BuildAsync(server);

        List<string> urls = new List<string>
        {
            $"/api/books/v1?libraryId={s.Books}",
            $"/api/books/v1?libraryId={s.Comics}",
            "/api/books/v1",
            "/api/books/v1?q=Zanzibar",
            "/api/books/v1?genre=Horror",
            "/api/books/v1?tag=hush-hush",
            $"/api/books/v1?ids={string.Join(",", s.SecretBooks)}",
            $"/api/books/v1?authorId={s.SharedAuthor}",
            $"/api/books/v1?libraryId={s.Books}&sort=author",
            $"/api/books/v1?libraryId={s.Books}&sort=series",
            "/api/books/v1/groups?group=author",
            "/api/books/v1/groups?group=series",
            "/api/books/v1/groups?group=genre",
            $"/api/books/v1/groups?libraryId={s.Comics}&group=series",
            $"/api/libraries/v1/{s.Books}/facets",
            $"/api/libraries/v1/{s.Comics}/series",
            $"/api/libraries/v1/{s.Comics}/series?q=Hidden",
            "/api/books/v1/discover?limit=100",
            "/api/books/v1/continue-reading?limit=100",
            "/api/books/v1/next-in-series?limit=100",
            "/api/books/v1/read-again?limit=100",
            $"/api/authors/v1/{s.SharedAuthor}",
            $"/api/series/v1/{s.OpenSeries}",
        };
        foreach (string q in new[] { "Zanzibar", "Quill", "Hidden", "Horror", "hush", "Nocturne", "Saga", "Ada" })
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

        // The admin sees each name in the same places (so the checks above are looking for
        // things that are really there).
        foreach ((string url, string name) in new[]
        {
            ("/api/books/v1", "Zanzibar"),
            ("/api/books/v1", "Nocturne"),
            ("/api/books/v1", "Hidden Comic"),
            ("/api/search/v1?q=Zanzibar", "Zanzibar"),
            ("/api/search/v1?q=Quill", "Quill Hidden"),
            ("/api/books/v1/groups?group=series", "Hidden Saga"),
            ("/api/books/v1/groups?group=genre", "Horror"),
            ("/api/books/v1/discover?limit=100", "Zanzibar"),
            ($"/api/books/v1?authorId={s.SharedAuthor}", "Nocturne"),
        })
        {
            string body = await s.Admin.GetStringAsync(url, Cancel);
            Assert.True(body.Contains(name), $"{url} as the admin has no \"{name}\": {body}");
        }

        // An author with a book on each side: each user counts the ones they can see.
        Assert.Equal(1, (await GetJson(s.Reader, $"/api/authors/v1/{s.SharedAuthor}")).GetProperty("bookCount").GetInt32());
        Assert.Equal(2, (await GetJson(s.Admin, $"/api/authors/v1/{s.SharedAuthor}")).GetProperty("bookCount").GetInt32());
        // An author or series with nothing the reader can see isn't there at all.
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.GetAsync($"/api/authors/v1/{s.SecretAuthor}", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.GetAsync($"/api/series/v1/{s.SecretSeries}", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await s.Admin.GetAsync($"/api/authors/v1/{s.SecretAuthor}", Cancel)).StatusCode);

        Assert.Equal(2, (await GetJson(s.Reader, "/api/books/v1")).GetProperty("total").GetInt32());
        Assert.Equal(6, (await GetJson(s.Admin, "/api/books/v1")).GetProperty("total").GetInt32());
        Assert.Equal(0, (await GetJson(s.Reader, $"/api/books/v1?ids={string.Join(",", s.SecretBooks)}")).GetProperty("total").GetInt32());
        JsonElement libraries = await GetJson(s.Reader, "/api/libraries/v1");
        Assert.Equal(1, BookCount(libraries, s.Books));
        Assert.Equal(1, BookCount(libraries, s.Comics));
        Assert.Equal(2, BookCount(await GetJson(s.Admin, "/api/libraries/v1"), s.Vault));
    }

    // Series of the same name in different libraries are shown as one. The row in a library
    // the reader can't see must not answer for the one they can: not by its id, and not by
    // lending its id or its spelling to a result.
    [Fact]
    public async Task ASeriesOfTheSameName_InALibraryTheUserCantSee_IsntTheirs()
    {
        using ServerFixture server = new ServerFixture();
        Scenario s = await Scenario.BuildAsync(server);
        long theirs = s.OpenSeries;
        long hidden = s.NamesakeSeries;

        // By its id it's exactly as an id that isn't there, in status and in body.
        foreach (string url in new[] { "/api/series/v1/{0}", "/api/books/v1?seriesId={0}", "/api/books/v1/groups?seriesId={0}&group=author" })
        {
            HttpResponseMessage forHidden = await s.Reader.GetAsync(string.Format(url, hidden), Cancel);
            HttpResponseMessage forNone = await s.Reader.GetAsync(string.Format(url, 999999), Cancel);
            Assert.Equal(forNone.StatusCode, forHidden.StatusCode);
            Assert.Equal(await forNone.Content.ReadAsStringAsync(Cancel), await forHidden.Content.ReadAsStringAsync(Cancel));
        }
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.GetAsync($"/api/series/v1/{hidden}", Cancel)).StatusCode);
        // Its listing is an empty one with a count, as a grid that's open on it expects.
        JsonElement none = await GetJson(s.Reader, $"/api/books/v1?seriesId={hidden}");
        Assert.Equal(0, none.GetProperty("total").GetInt32());
        Assert.Equal(0, none.GetProperty("books").GetArrayLength());

        // Their own series has their one book, spelled their way; nothing says OPEN SAGA.
        JsonElement mine = await GetJson(s.Reader, $"/api/series/v1/{theirs}");
        Assert.Equal("Open Saga", mine.GetProperty("name").GetString());
        Assert.Equal(1, mine.GetProperty("bookCount").GetInt32());
        foreach (string url in new[] { "/api/search/v1?q=saga", $"/api/books/v1?seriesId={theirs}", "/api/books/v1/groups?group=series", $"/api/books/v1/{s.OpenBook}" })
        {
            string body = await s.Reader.GetStringAsync(url, Cancel);
            Assert.False(body.Contains("OPEN SAGA", StringComparison.Ordinal), $"{url} has the hidden spelling: {body}");
        }
        JsonElement hit = (await GetJson(s.Reader, "/api/search/v1?q=open+saga&kinds=series")).GetProperty("results").EnumerateArray().Single();
        Assert.Equal(theirs, hit.GetProperty("id").GetInt64());
        Assert.Equal(1, hit.GetProperty("bookCount").GetInt32());

        // The admin sees both libraries' books under the one name, and can open either row.
        Assert.Equal(2, (await GetJson(s.Admin, $"/api/series/v1/{theirs}")).GetProperty("bookCount").GetInt32());
        Assert.Equal("OPEN SAGA", (await GetJson(s.Admin, $"/api/series/v1/{hidden}")).GetProperty("name").GetString());
    }

    [Fact]
    public async Task WhatAUserSees_FollowsTheSwitchAndTheTicks()
    {
        using ServerFixture server = new ServerFixture();
        Scenario s = await Scenario.BuildAsync(server);

        // New users see everything unless told otherwise; one with nothing ticked sees nothing.
        (HttpClient everything, long _) = await s.AddUserAsync("everything", new { username = "everything", password = Scenario.Password, role = "user" });
        (HttpClient nothing, long _) = await s.AddUserAsync("nothing",
            new { username = "nothing", password = Scenario.Password, role = "user", allLibraries = false });
        Assert.Equal(6, await Total(everything));
        Assert.Equal(0, await Total(nothing));
        Assert.Equal(0, (await GetJson(nothing, "/api/search/v1?q=Open")).GetProperty("total").GetInt32());
        Assert.Equal(0, (await GetJson(nothing, "/api/books/v1/discover?limit=100")).GetProperty("books").GetArrayLength());

        // The reader starts with two libraries ticked.
        Assert.Equal(2, await Total(s.Reader));
        JsonElement reader = await GetJson(s.Admin, $"/api/users/v1/{s.ReaderId}");
        Assert.False(reader.GetProperty("allLibraries").GetBoolean());
        Assert.Equal(new[] { s.Books, s.Comics }, reader.GetProperty("libraryIds").EnumerateArray().Select(id => id.GetInt64()));

        // Switched to every library: everything shows, and the ticks are kept.
        JsonElement on = await Put(s.Admin, s.ReaderId, new { username = "reader", role = "user", allLibraries = true });
        Assert.True(on.GetProperty("allLibraries").GetBoolean());
        Assert.Equal(2, on.GetProperty("libraryIds").GetArrayLength());
        Assert.Equal(6, await Total(s.Reader));
        Assert.Contains("Zanzibar", await s.Reader.GetStringAsync("/api/search/v1?q=Zanzibar", Cancel));

        // Switched back with nothing else said: the same two libraries again.
        await Put(s.Admin, s.ReaderId, new { username = "reader", role = "user", allLibraries = false });
        Assert.Equal(2, await Total(s.Reader));

        // Other ticks replace them; a rename alone changes nothing.
        JsonElement vault = await Put(s.Admin, s.ReaderId, new { username = "reader", role = "user", libraryIds = new[] { s.Vault } });
        Assert.Equal(new[] { s.Vault }, vault.GetProperty("libraryIds").EnumerateArray().Select(id => id.GetInt64()));
        Assert.Equal(new[] { "Nocturne", "Zanzibar Secret" }, await Titles(s.Reader));
        JsonElement renamed = await Put(s.Admin, s.ReaderId, new { username = "reader two", role = "user" });
        Assert.False(renamed.GetProperty("allLibraries").GetBoolean());
        Assert.Equal(new[] { "Nocturne", "Zanzibar Secret" }, await Titles(s.Reader));

        // A library that's removed takes its ticks with it.
        (await s.Admin.DeleteAsync($"/api/libraries/v1/{s.Vault}", Cancel)).EnsureSuccessStatusCode();
        Assert.Equal(0, (await GetJson(s.Admin, $"/api/users/v1/{s.ReaderId}")).GetProperty("libraryIds").GetArrayLength());
        Assert.Equal(0, await Total(s.Reader));
    }

    [Fact]
    public async Task AnAdminSeesEveryLibrary_WhateverTheirSwitchSays()
    {
        using ServerFixture server = new ServerFixture();
        Scenario s = await Scenario.BuildAsync(server);
        (HttpClient second, long id) = await s.AddUserAsync("second",
            new { username = "second", password = Scenario.Password, role = "admin", allLibraries = false, libraryIds = new[] { s.Books } });

        Assert.Equal(6, await Total(second));
        JsonElement stored = await GetJson(s.Admin, $"/api/users/v1/{id}");
        Assert.False(stored.GetProperty("allLibraries").GetBoolean());

        // Made a user, what was set for them applies.
        await Put(s.Admin, id, new { username = "second", role = "user" });
        Assert.Equal(new[] { "Open Book" }, await Titles(second));
    }

    [Fact]
    public async Task ALibraryThatIsntThere_CantBeTicked()
    {
        using ServerFixture server = new ServerFixture();
        Scenario s = await Scenario.BuildAsync(server);

        HttpResponseMessage added = await s.Admin.PostAsJsonAsync("/api/users/v1",
            new { username = "third", password = Scenario.Password, role = "user", allLibraries = false, libraryIds = new[] { s.Books, 999999 } }, Cancel);
        await AssertProblem(added, HttpStatusCode.BadRequest, "invalid-library");
        HttpResponseMessage updated = await s.Admin.PutAsJsonAsync($"/api/users/v1/{s.ReaderId}",
            new { username = "renamed", role = "user", libraryIds = new[] { 999999 } }, Cancel);
        await AssertProblem(updated, HttpStatusCode.BadRequest, "invalid-library");

        // Nothing was changed by either.
        JsonElement users = await GetJson(s.Admin, "/api/users/v1");
        Assert.DoesNotContain(users.GetProperty("users").EnumerateArray(), u => u.GetProperty("username").GetString() == "third");
        JsonElement reader = await GetJson(s.Admin, $"/api/users/v1/{s.ReaderId}");
        Assert.Equal("reader", reader.GetProperty("username").GetString());
        Assert.Equal(new[] { s.Books, s.Comics }, reader.GetProperty("libraryIds").EnumerateArray().Select(id => id.GetInt64()));

        // Only an admin sets it.
        HttpResponseMessage own = await s.Reader.PutAsJsonAsync($"/api/users/v1/{s.ReaderId}",
            new { username = "reader", role = "user", allLibraries = true }, Cancel);
        Assert.Equal(HttpStatusCode.Forbidden, own.StatusCode);
        Assert.Equal(2, await Total(s.Reader));
    }

    // Every route that reaches a book, a file, a series or a library by its id.
    [Fact]
    public async Task EverythingById_IsNotFound_InALibraryTheUserCantSee()
    {
        using ServerFixture server = new ServerFixture();
        Scenario s = await Scenario.BuildAsync(server);
        long book = s.SecretBook;
        long edition = s.EditionOf(book);
        long file = s.FileOf(book);
        long comic = s.SecretComic;
        long comicFile = s.FileOf(comic);
        HttpClient r = s.Reader;
        ByteArrayContent image = new ByteArrayContent(SampleFiles.Jpeg(30, 45));
        image.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");

        List<(string What, HttpResponseMessage Response)> answers = new List<(string, HttpResponseMessage)>
        {
            ("GET book", await r.GetAsync($"/api/books/v1/{book}", Cancel)),
            ("PUT book", await r.PutAsJsonAsync($"/api/books/v1/{book}", new { title = "Mine now" }, Cancel)),
            ("PUT edition", await r.PutAsJsonAsync($"/api/books/v1/{book}/editions/{edition}", new { }, Cancel)),
            ("GET identify", await r.GetAsync($"/api/books/v1/{book}/identify?title=Zanzibar", Cancel)),
            ("POST identify", await r.PostAsJsonAsync($"/api/books/v1/{book}/identify", new { editionKey = "/books/OL1M" }, Cancel)),
            ("POST refresh", await r.PostAsJsonAsync($"/api/books/v1/{book}/refresh", new { }, Cancel)),
            ("GET covers", await r.GetAsync($"/api/books/v1/{book}/editions/{edition}/covers", Cancel)),
            ("GET embedded cover", await r.GetAsync($"/api/books/v1/{book}/editions/{edition}/covers/embedded", Cancel)),
            ("PUT cover", await r.PutAsJsonAsync($"/api/books/v1/{book}/editions/{edition}/cover", new { source = "embedded" }, Cancel)),
            ("POST cover", await r.PostAsync($"/api/books/v1/{book}/editions/{edition}/cover", image, Cancel)),
            ("DELETE cover", await r.DeleteAsync($"/api/books/v1/{book}/editions/{edition}/cover", Cancel)),
            ("GET download", await r.GetAsync($"/api/books/v1/{book}/files/{file}/download", Cancel)),
            ("GET comic pages", await r.GetAsync($"/api/books/v1/{comic}/files/{comicFile}/pages", Cancel)),
            ("GET comic page", await r.GetAsync($"/api/books/v1/{comic}/files/{comicFile}/pages/0", Cancel)),
            ("GET progress", await r.GetAsync($"/api/books/v1/{book}/progress", Cancel)),
            ("PUT position", await r.PutAsJsonAsync($"/api/books/v1/{book}/editions/{edition}/progress",
                new { fileId = file, resourceIndex = 0, progression = 0.5, anchorKind = "none" }, Cancel)),
            ("PUT status", await r.PutAsJsonAsync($"/api/books/v1/{book}/status", new { status = "finished" }, Cancel)),
            ("POST start-over", await r.PostAsJsonAsync($"/api/books/v1/{book}/start-over", new { }, Cancel)),
            ("PUT resources", await r.PutAsJsonAsync($"/api/books/v1/{book}/files/{file}/resources", new { sizes = new[] { 100L } }, Cancel)),
            ("GET bookmarks", await r.GetAsync($"/api/books/v1/{book}/files/{file}/bookmarks", Cancel)),
            ("POST bookmark", await r.PostAsJsonAsync($"/api/books/v1/{book}/files/{file}/bookmarks",
                new { resourceIndex = 0, progression = 0.5, anchorKind = "none" }, Cancel)),
            ("DELETE bookmark", await r.DeleteAsync($"/api/books/v1/{book}/files/{file}/bookmarks/{s.AdminsBookmark}", Cancel)),
            ("GET author", await r.GetAsync($"/api/authors/v1/{s.SecretAuthor}", Cancel)),
            ("GET series", await r.GetAsync($"/api/series/v1/{s.SecretSeries}", Cancel)),
            ("GET comic series", await r.GetAsync($"/api/series/v1/{s.SecretComicSeries}", Cancel)),
            ("PUT comic direction", await r.PutAsJsonAsync($"/api/series/v1/{s.SecretComicSeries}/editions/{s.SecretComicSeriesEdition}",
                new { readingDirection = "rtl" }, Cancel)),
            ("GET books of the library", await r.GetAsync($"/api/books/v1?libraryId={s.Vault}", Cancel)),
            ("GET groups of the library", await r.GetAsync($"/api/books/v1/groups?libraryId={s.Vault}&group=author", Cancel)),
            ("GET facets", await r.GetAsync($"/api/libraries/v1/{s.Vault}/facets", Cancel)),
            ("GET comic series list", await r.GetAsync($"/api/libraries/v1/{s.VaultComics}/series", Cancel)),
            ("POST upload check", await r.PostAsJsonAsync("/api/uploads/v1/check", new { libraryId = s.Vault }, Cancel)),
            ("POST upload", await r.PostAsJsonAsync("/api/uploads/v1", new { libraryId = s.Vault, fileName = "New.epub", size = 10 }, Cancel)),
        };

        foreach ((string what, HttpResponseMessage response) in answers)
        {
            string body = await response.Content.ReadAsStringAsync(Cancel);
            Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{what}: {(int)response.StatusCode} {body}");
            AssertNoSecrets(what, body);
        }

        // The libraries list has only the reader's, and the downloads check knows none of the files.
        JsonElement libraries = await GetJson(r, "/api/libraries/v1");
        Assert.Equal(new[] { "Books", "Comics" }, libraries.GetProperty("libraries").EnumerateArray().Select(l => l.GetProperty("name").GetString()));
        Assert.Equal(0, (await GetJson(r, $"/api/files/v1?ids={file},{comicFile}")).GetProperty("files").GetArrayLength());
        // Someone admins manage is still forbidden, not hidden.
        Assert.Equal(HttpStatusCode.Forbidden, (await r.GetAsync($"/api/libraries/v1/{s.Vault}", Cancel)).StatusCode);

        // Nothing the reader tried was written, and the folder wasn't touched.
        Assert.Equal(0L, s.Scalar($"SELECT COUNT(*) FROM progress WHERE user_id = {s.ReaderId}"));
        Assert.Equal(0L, s.Scalar($"SELECT COUNT(*) FROM reading_status WHERE user_id = {s.ReaderId}"));
        Assert.Equal(0L, s.Scalar($"SELECT COUNT(*) FROM bookmark WHERE user_id = {s.ReaderId}"));
        Assert.Equal("Zanzibar Secret", s.Text($"SELECT title FROM book WHERE id = {book}"));
        Assert.Equal(1L, s.Scalar("SELECT COUNT(*) FROM bookmark"));
        Assert.Equal(0L, s.Scalar($"SELECT COUNT(*) FROM series_edition WHERE id = {s.SecretComicSeriesEdition} AND reading_direction IS NOT NULL"));
        Assert.False(Directory.Exists(Path.Combine(server.LibraryRoot, "Vault", ".armaria-uploads")));

        // The admin can open all of it (so those were real things, really refused).
        foreach (string url in new[]
        {
            $"/api/books/v1/{book}", $"/api/books/v1/{book}/files/{file}/download", $"/api/books/v1/{comic}/files/{comicFile}/pages/0",
            $"/api/books/v1/{book}/progress", $"/api/books/v1/{book}/files/{file}/bookmarks", $"/api/books/v1/{book}/editions/{edition}/covers",
            $"/api/series/v1/{s.SecretSeries}", $"/api/series/v1/{s.SecretComicSeries}", $"/api/authors/v1/{s.SecretAuthor}",
            $"/api/books/v1?libraryId={s.Vault}", $"/api/libraries/v1/{s.Vault}/facets", $"/api/libraries/v1/{s.VaultComics}/series",
        })
        {
            HttpResponseMessage response = await s.Admin.GetAsync(url, Cancel);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{url} as the admin: {(int)response.StatusCode}");
        }
        Assert.Equal(2, (await GetJson(s.Admin, $"/api/files/v1?ids={file},{comicFile}")).GetProperty("files").GetArrayLength());
    }

    // The e-reader catalog and KOReader sync sign in as the same user, with a device password.
    [Fact]
    public async Task EReaders_FollowTheSameRule()
    {
        using ServerFixture server = new ServerFixture();
        Scenario s = await Scenario.BuildAsync(server);
        long book = s.SecretBook;
        long file = s.FileOf(book);
        long comic = s.SecretComic;
        long comicFile = s.FileOf(comic);
        string md5 = s.Text($"SELECT st.koreader_md5 FROM stored_file st JOIN file f ON f.stored_file_id = st.id WHERE f.id = {file}");
        string openMd5 = s.Text($"SELECT st.koreader_md5 FROM stored_file st JOIN file f ON f.stored_file_id = st.id WHERE f.id = {s.FileOf(s.OpenBook)}");
        (HttpClient opds, HttpClient kobo, string key) = await s.AddEReaderAsync(s.Reader, "reader");
        (HttpClient adminOpds, HttpClient _, string _) = await s.AddEReaderAsync(s.Admin, ServerFixture.AdminUsername);

        // What the catalog lists never names anything from the libraries the reader can't see.
        foreach (string url in new[]
        {
            "/opds", "/opds/continue", "/opds/search?q=Ada",
            $"/opds/libraries/{s.Books}", $"/opds/libraries/{s.Books}/recent", $"/opds/libraries/{s.Books}/books", $"/opds/libraries/{s.Books}/authors",
            $"/opds/libraries/{s.Books}/series", $"/opds/libraries/{s.Books}/genres", $"/opds/libraries/{s.Books}/genre?name=Fantasy",
            $"/opds/libraries/{s.Comics}/series", $"/opds/authors/{s.SharedAuthor}", $"/opds/series/{s.OpenSeries}",
        })
        {
            HttpResponseMessage response = await opds.GetAsync(url, Cancel);
            string body = await response.Content.ReadAsStringAsync(Cancel);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{url}: {(int)response.StatusCode} {body}");
            AssertNoSecrets(url, body);
            Assert.False(body.Contains("Vault"), $"{url} names a library the reader can't see: {body}");
        }

        // Searching for them by name finds nothing (the feed repeats the words searched for).
        foreach (string q in new[] { "Zanzibar", "Quill", "Hidden", "Nocturne" })
        {
            string found = await opds.GetStringAsync($"/opds/search?q={q}", Cancel);
            Assert.False(found.Contains("<entry"), $"Searching the catalog for {q}: {found}");
            Assert.Contains("<entry", await adminOpds.GetStringAsync($"/opds/search?q={q}", Cancel));
        }

        // By id, it isn't there.
        foreach (string url in new[]
        {
            $"/opds/libraries/{s.Vault}", $"/opds/libraries/{s.Vault}/recent", $"/opds/libraries/{s.Vault}/books", $"/opds/libraries/{s.Vault}/authors",
            $"/opds/libraries/{s.Vault}/series", $"/opds/libraries/{s.Vault}/genres", $"/opds/libraries/{s.Vault}/genre?name=Horror",
            $"/opds/libraries/{s.VaultComics}/series", $"/opds/authors/{s.SecretAuthor}", $"/opds/authors/{s.SharedAuthor}?library={s.Vault}",
            $"/opds/series/{s.SecretSeries}", $"/opds/series/{s.NamesakeSeries}", $"/opds/series/{s.SecretComicSeries}",
            $"/opds/series/{s.SecretComicSeries}/editions/{s.SecretComicSeriesEdition}",
            $"/opds/books/{book}/files/{file}", $"/opds/books/{comic}/files/{comicFile}/pages/0",
        })
        {
            HttpResponseMessage response = await opds.GetAsync(url, Cancel);
            string body = await response.Content.ReadAsStringAsync(Cancel);
            Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{url}: {(int)response.StatusCode} {body}");
            AssertNoSecrets(url, body);
            HttpResponseMessage asAdmin = await adminOpds.GetAsync(url, Cancel);
            Assert.True(asAdmin.StatusCode == HttpStatusCode.OK, $"{url} as the admin: {(int)asAdmin.StatusCode}");
        }
        // Streaming a page of a comic they can't see records nothing either.
        Assert.Equal(0L, s.Scalar($"SELECT COUNT(*) FROM progress WHERE user_id = {s.ReaderId}"));

        // KOReader sync: a book they can't see is a book Armaria doesn't have. A push and a
        // status are answered as saved and dropped; a pull has nothing.
        await Send(kobo, HttpMethod.Put, "/kosync/syncs/progress",
            JsonSerializer.Serialize(new { document = md5, progress = "/body/DocFragment[1]/body/p[1]/text().0", percentage = 0.5, device = "Kobo", device_id = "ABC" }), "reader", key);
        await Send(kobo, HttpMethod.Put, "/kosync/syncs/status", JsonSerializer.Serialize(new { document = md5, status = "complete" }), "reader", key);
        Assert.Equal("{}", await Send(kobo, HttpMethod.Get, $"/kosync/syncs/progress/{md5}", null, "reader", key));
        Assert.Equal(0L, s.Scalar($"SELECT COUNT(*) FROM progress WHERE user_id = {s.ReaderId}"));
        Assert.Equal(0L, s.Scalar($"SELECT COUNT(*) FROM reading_status WHERE user_id = {s.ReaderId}"));
        Assert.Equal(0L, s.Scalar("SELECT COUNT(*) FROM koreader_last_push"));

        // The same for a book they can see does land.
        await Send(kobo, HttpMethod.Put, "/kosync/syncs/status", JsonSerializer.Serialize(new { document = openMd5, status = "complete" }), "reader", key);
        Assert.Equal(1L, s.Scalar($"SELECT COUNT(*) FROM reading_status WHERE user_id = {s.ReaderId} AND status = 'finished'"));
    }

    // Decided: what a user read in a library they lose is kept and hidden, and comes back
    // with the library.
    [Fact]
    public async Task LosingALibrary_HidesWhatWasReadThere_AndGettingItBackShowsItAgain()
    {
        using ServerFixture server = new ServerFixture();
        Scenario s = await Scenario.BuildAsync(server);
        long book = s.SecretBook;
        long edition = s.EditionOf(book);
        long file = s.FileOf(book);
        string bookmarks = $"/api/books/v1/{book}/files/{file}/bookmarks";
        await Put(s.Admin, s.ReaderId, new { username = "reader", role = "user", allLibraries = true });
        (await s.Reader.PutAsJsonAsync($"/api/books/v1/{book}/editions/{edition}/progress",
            new { fileId = file, resourceIndex = 0, progression = 0.5, anchorKind = "none" }, Cancel)).EnsureSuccessStatusCode();
        (await s.Reader.PostAsJsonAsync(bookmarks, new { resourceIndex = 0, progression = 0.25, anchorKind = "none" }, Cancel)).EnsureSuccessStatusCode();
        Assert.Contains("Zanzibar", await s.Reader.GetStringAsync("/api/books/v1/continue-reading?limit=100", Cancel));
        Assert.Equal(1, (await GetJson(s.Reader, $"/api/files/v1?ids={file}")).GetProperty("files").GetArrayLength());

        await Put(s.Admin, s.ReaderId, new { username = "reader", role = "user", allLibraries = false });

        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.GetAsync($"/api/books/v1/{book}/progress", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.GetAsync(bookmarks, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.GetAsync($"/api/books/v1/{book}/files/{file}/download", Cancel)).StatusCode);
        foreach (string row in new[] { "continue-reading", "next-in-series", "read-again", "discover" })
        {
            AssertNoSecrets(row, await s.Reader.GetStringAsync($"/api/books/v1/{row}?limit=100", Cancel));
        }
        // The downloads check no longer knows the file, which is how the app removes its copy.
        Assert.Equal(0, (await GetJson(s.Reader, $"/api/files/v1?ids={file}")).GetProperty("files").GetArrayLength());
        // It's all still stored.
        Assert.Equal(1L, s.Scalar($"SELECT COUNT(*) FROM progress WHERE user_id = {s.ReaderId}"));
        Assert.Equal(1L, s.Scalar($"SELECT COUNT(*) FROM bookmark WHERE user_id = {s.ReaderId}"));
        Assert.Equal(1L, s.Scalar($"SELECT COUNT(*) FROM reading_status WHERE user_id = {s.ReaderId}"));

        await Put(s.Admin, s.ReaderId, new { username = "reader", role = "user", allLibraries = true });

        JsonElement progress = await GetJson(s.Reader, $"/api/books/v1/{book}/progress");
        Assert.Equal("in_progress", progress.GetProperty("status").GetString());
        Assert.Equal(1, progress.GetProperty("positions").GetArrayLength());
        Assert.Equal(1, (await GetJson(s.Reader, bookmarks)).GetProperty("bookmarks").GetArrayLength());
        Assert.Contains("Zanzibar", await s.Reader.GetStringAsync("/api/books/v1/continue-reading?limit=100", Cancel));
    }

    [Fact]
    public async Task AnUploadUnderWay_StopsWhenItsLibraryIsTakenAway()
    {
        using ServerFixture server = new ServerFixture();
        Scenario s = await Scenario.BuildAsync(server);
        HttpResponseMessage started = await s.Reader.PostAsJsonAsync("/api/uploads/v1", new { libraryId = s.Books, fileName = "New.epub", size = 10 }, Cancel);
        string id = (await ReadJson(started)).GetProperty("id").GetString();
        string staging = Path.Combine(server.LibraryRoot, "Books", ".armaria-uploads");
        Assert.Equal(HttpStatusCode.Conflict, (await s.Reader.PostAsJsonAsync($"/api/uploads/v1/{id}/preview", new { }, Cancel)).StatusCode);
        Assert.Single(Directory.GetFiles(staging));

        await Put(s.Admin, s.ReaderId, new { username = "reader", role = "user", libraryIds = new[] { s.Comics } });

        // No more of it is taken, and what was staged is removed.
        ByteArrayContent piece = new ByteArrayContent(new byte[10]);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.PutAsync($"/api/uploads/v1/{id}/content?offset=0", piece, Cancel)).StatusCode);
        Assert.Empty(Directory.GetFiles(staging));
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.GetAsync($"/api/uploads/v1/{id}", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.GetAsync($"/api/uploads/v1/{id}/cover", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.DeleteAsync($"/api/uploads/v1/{id}", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.PostAsJsonAsync($"/api/uploads/v1/{id}/preview", new { }, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.PostAsJsonAsync($"/api/uploads/v1/{id}/add", new { }, Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.PostAsJsonAsync("/api/uploads/v1/check", new { libraryId = s.Books }, Cancel)).StatusCode);
    }

    // An open app hears about changes to books by their ids: never one it couldn't fetch.
    [Fact]
    public async Task LiveHints_NeverNameABookInALibraryTheUserCantSee()
    {
        using ServerFixture server = new ServerFixture();
        Scenario s = await Scenario.BuildAsync(server);
        using ClientWebSocket socket = new ClientWebSocket();
        socket.Options.Cookies = s.ReaderCookies;
        await socket.ConnectAsync(new Uri(new Uri(server.Client.BaseAddress.ToString().Replace("http://", "ws://")), "/api/live/v1"), Cancel);

        long open = s.OpenBook;
        long secret = s.SecretBook;
        long[] hidden = s.SecretBooks;

        // The hidden one first, so it would be in the same batch or an earlier one.
        (await s.Admin.PutAsJsonAsync($"/api/books/v1/{secret}", new { title = "Zanzibar Secret, edited" }, Cancel)).EnsureSuccessStatusCode();
        (await s.Admin.PutAsJsonAsync($"/api/books/v1/{open}", new { title = "Open Book, edited" }, Cancel)).EnsureSuccessStatusCode();

        HashSet<long> heard = new HashSet<long>();
        DateTime end = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (!heard.Contains(open) && DateTime.UtcNow < end)
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
            timeout.CancelAfter(end - DateTime.UtcNow);
            byte[] buffer = new byte[8192];
            WebSocketReceiveResult received = await socket.ReceiveAsync(buffer, timeout.Token);
            string text = Encoding.UTF8.GetString(buffer, 0, received.Count);
            AssertNoSecrets("a live hint", text);
            JsonElement hint = JsonDocument.Parse(text).RootElement;
            if (hint.GetProperty("type").GetString() == "books")
            {
                foreach (string list in new[] { "added", "updated", "removed" })
                {
                    heard.UnionWith(hint.GetProperty(list).EnumerateArray().Select(id => id.GetInt64()));
                }
            }
        }
        // Other books of theirs may be in there too (covers being made after the scan), but
        // none from the libraries they can't see.
        Assert.Contains(open, heard);
        Assert.Empty(heard.Intersect(hidden));
    }

    // What an open app goes on: its live connection hears an "account" hint, and by then the
    // change is already so (the app asks for its libraries and its downloaded files again).
    [Fact]
    public async Task AnOpenApp_IsTold_WhenItsLibrariesChange()
    {
        using ServerFixture server = new ServerFixture();
        Scenario s = await Scenario.BuildAsync(server);
        long file = s.FileOf(s.OpenBook);
        using ClientWebSocket socket = new ClientWebSocket();
        socket.Options.Cookies = s.ReaderCookies;
        await socket.ConnectAsync(new Uri(new Uri(server.Client.BaseAddress.ToString().Replace("http://", "ws://")), "/api/live/v1"), Cancel);

        // Saying what's already so tells nobody; taking a library away does.
        await Put(s.Admin, s.ReaderId, new { username = "reader", role = "user", allLibraries = false, libraryIds = new[] { s.Books, s.Comics } });
        await Put(s.Admin, s.ReaderId, new { username = "reader", role = "user", libraryIds = new[] { s.Comics } });
        await HearAccount(socket);
        Assert.Equal(new[] { "Comics" }, await LibraryNames(s.Reader));
        Assert.Equal(0, (await GetJson(s.Reader, $"/api/files/v1?ids={file}")).GetProperty("files").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await s.Reader.GetAsync($"/api/books/v1/{s.OpenBook}", Cancel)).StatusCode);

        // Given back, and then every library through the switch.
        await Put(s.Admin, s.ReaderId, new { username = "reader", role = "user", libraryIds = new[] { s.Books, s.Comics } });
        await HearAccount(socket);
        Assert.Equal(new[] { "Books", "Comics" }, await LibraryNames(s.Reader));
        Assert.Equal(1, (await GetJson(s.Reader, $"/api/files/v1?ids={file}")).GetProperty("files").GetArrayLength());

        await Put(s.Admin, s.ReaderId, new { username = "reader", role = "user", allLibraries = true });
        await HearAccount(socket);
        Assert.Equal(new[] { "Books", "Comics", "Vault", "Vault Comics" }, await LibraryNames(s.Reader));
    }

    // Reads the connection until an "account" hint (book hints may come first: covers being
    // made after the scan).
    private static async Task HearAccount(ClientWebSocket socket)
    {
        bool heard = false;
        DateTime end = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (!heard && DateTime.UtcNow < end)
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
            timeout.CancelAfter(end - DateTime.UtcNow);
            byte[] buffer = new byte[8192];
            WebSocketReceiveResult received = await socket.ReceiveAsync(buffer, timeout.Token);
            heard = Encoding.UTF8.GetString(buffer, 0, received.Count) == "{\"type\":\"account\"}";
        }
        Assert.True(heard, "No account hint arrived.");
    }

    private static async Task<string[]> LibraryNames(HttpClient client)
    {
        JsonElement libraries = (await GetJson(client, "/api/libraries/v1")).GetProperty("libraries");
        return libraries.EnumerateArray().Select(library => library.GetProperty("name").GetString()).OrderBy(name => name).ToArray();
    }

    private static void AssertNoSecrets(string what, string body)
    {
        foreach (string secret in Secrets)
        {
            Assert.False(body.Contains(secret, StringComparison.OrdinalIgnoreCase), $"{what} mentions \"{secret}\": {body}");
        }
    }

    // KOReader's request: the vendor Accept, JSON, x-auth-user and x-auth-key. Returns the body of a 200.
    private static async Task<string> Send(HttpClient client, HttpMethod method, string url, string body, string user, string key)
    {
        HttpRequestMessage request = new HttpRequestMessage(method, url);
        request.Headers.Add("Accept", "application/vnd.koreader.v1+json");
        request.Headers.Add("x-auth-user", user);
        request.Headers.Add("x-auth-key", key);
        if (body != null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }
        HttpResponseMessage response = await client.SendAsync(request, Cancel);
        string text = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{method} {url}: {(int)response.StatusCode} {text}");
        return text;
    }

    private static async Task<int> Total(HttpClient client)
    {
        return (await GetJson(client, "/api/books/v1")).GetProperty("total").GetInt32();
    }

    private static async Task<string[]> Titles(HttpClient client)
    {
        JsonElement books = (await GetJson(client, "/api/books/v1")).GetProperty("books");
        return books.EnumerateArray().Select(book => book.GetProperty("title").GetString()).OrderBy(title => title).ToArray();
    }

    private static async Task<JsonElement> Put(HttpClient admin, long userId, object body)
    {
        return await ReadJson(await admin.PutAsJsonAsync($"/api/users/v1/{userId}", body, Cancel));
    }

    private static int BookCount(JsonElement libraries, long id)
    {
        return libraries.GetProperty("libraries").EnumerateArray().First(l => l.GetProperty("id").GetInt64() == id).GetProperty("bookCount").GetInt32();
    }

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        string body = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(response.StatusCode == status, $"{(int)response.StatusCode} {body}");
        Assert.Equal(code, JsonDocument.Parse(body).RootElement.GetProperty("code").GetString());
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

    // Four libraries scanned from real files. The reader is given the first and third:
    //   Books:        "Open Book" by Ada Open (Open Saga, Fantasy, everyday)
    //   Vault:        "Zanzibar Secret" by Quill Hidden (Hidden Saga, Horror, hush-hush),
    //                 and "Nocturne" by Ada Open (OPEN SAGA), so one author is on both sides,
    //                 and so is one series name, spelled its own way there
    //   Comics:       "Open Comic" v01
    //   Vault Comics: "Hidden Comic" v01 and v02
    private sealed class Scenario
    {
        public const string Password = "integration-test-reader";

        public HttpClient Admin { get; private set; }
        public HttpClient Reader { get; private set; }
        public CookieContainer ReaderCookies { get; private set; }
        public long ReaderId { get; private set; }
        public long Books { get; private set; }
        public long Vault { get; private set; }
        public long Comics { get; private set; }
        public long VaultComics { get; private set; }
        public long OpenBook => Ids("SELECT id FROM book WHERE title = 'Open Book'").Single();
        public long SecretBook => Ids("SELECT id FROM book WHERE title = 'Zanzibar Secret'").Single();
        public long SecretComic => Ids($"SELECT id FROM book WHERE library_id = {VaultComics} ORDER BY volume_number").First();
        public long SecretComicSeries => Ids("SELECT id FROM series WHERE name = 'Hidden Comic'").Single();
        public long SecretComicSeriesEdition => Ids($"SELECT id FROM series_edition WHERE series_id = {SecretComicSeries}").Single();
        // A bookmark the admin made in the secret book, for the reader to try to remove.
        public long AdminsBookmark { get; private set; }
        public long[] SecretBooks => Ids($"SELECT id FROM book WHERE library_id IN ({Vault}, {VaultComics}) ORDER BY id");
        public long SharedAuthor => Ids("SELECT id FROM person WHERE name = 'Ada Open'").Single();
        public long SecretAuthor => Ids("SELECT id FROM person WHERE name = 'Quill Hidden'").Single();
        public long OpenSeries => Ids("SELECT id FROM series WHERE name = 'Open Saga'").Single();
        public long SecretSeries => Ids("SELECT id FROM series WHERE name = 'Hidden Saga'").Single();
        // The Vault's own series row with the name of a series the reader can see.
        public long NamesakeSeries => Ids("SELECT id FROM series WHERE name = 'OPEN SAGA'").Single();

        private readonly Dictionary<string, CookieContainer> _cookies = new Dictionary<string, CookieContainer>();
        private ServerFixture _server;

        public static async Task<Scenario> BuildAsync(ServerFixture server)
        {
            Scenario s = new Scenario { _server = server, Admin = server.Client };
            (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
            string books = Path.Combine(server.LibraryRoot, "Books");
            TestLibraryFiles.WriteEpub(Path.Combine(books, "Ada Open", "Open Book", "Open Book.epub"), "Open Book", "Ada Open", "Open Saga", "Fantasy", "everyday");
            string vault = Path.Combine(server.LibraryRoot, "Vault");
            TestLibraryFiles.WriteEpub(Path.Combine(vault, "Quill Hidden", "Zanzibar Secret", "Zanzibar Secret.epub"), "Zanzibar Secret", "Quill Hidden",
                "Hidden Saga", "Horror", "hush-hush");
            TestLibraryFiles.WriteEpub(Path.Combine(vault, "Ada Open", "Nocturne", "Nocturne.epub"), "Nocturne", "Ada Open", "OPEN SAGA", "Fantasy", "everyday");
            string comics = Path.Combine(server.LibraryRoot, "Comics");
            TestLibraryFiles.WriteCbz(Path.Combine(comics, "Open Comic", "Open Comic v01.cbz"));
            string vaultComics = Path.Combine(server.LibraryRoot, "Vault Comics");
            TestLibraryFiles.WriteCbz(Path.Combine(vaultComics, "Hidden Comic", "Hidden Comic v01.cbz"));
            TestLibraryFiles.WriteCbz(Path.Combine(vaultComics, "Hidden Comic", "Hidden Comic v02.cbz"));
            s.Books = await TestLibraryFiles.AddLibraryAsync(server, "Books", books, "books");
            s.Vault = await TestLibraryFiles.AddLibraryAsync(server, "Vault", vault, "books");
            s.Comics = await TestLibraryFiles.AddLibraryAsync(server, "Comics", comics, "comics");
            s.VaultComics = await TestLibraryFiles.AddLibraryAsync(server, "Vault Comics", vaultComics, "comics");

            (s.Reader, s.ReaderId) = await s.AddUserAsync("reader",
                new { username = "reader", password = Password, role = "user", canUpload = true, allLibraries = false, libraryIds = new[] { s.Books, s.Comics } });
            s.ReaderCookies = s._cookies["reader"];
            HttpResponseMessage marked = await s.Admin.PostAsJsonAsync($"/api/books/v1/{s.SecretBook}/files/{s.FileOf(s.SecretBook)}/bookmarks",
                new { resourceIndex = 0, progression = 0.5, anchorKind = "none" }, Cancel);
            s.AdminsBookmark = (await ReadJson(marked)).GetProperty("id").GetInt64();
            return s;
        }

        // Added by the admin through the API, then signed in on a client of their own.
        public async Task<(HttpClient Client, long Id)> AddUserAsync(string username, object body)
        {
            HttpResponseMessage added = await Admin.PostAsJsonAsync("/api/users/v1", body, Cancel);
            long id = (await ReadJson(added)).GetProperty("id").GetInt64();
            _cookies[username] = new CookieContainer();
            HttpClient client = new HttpClient(new HttpClientHandler { CookieContainer = _cookies[username] }) { BaseAddress = _server.Client.BaseAddress };
            (await client.PostAsJsonAsync("/api/sessions/v1",
                new { username, password = Password, installId = username + "-phone", deviceName = "Phone" }, Cancel)).EnsureSuccessStatusCode();
            return (client, id);
        }

        // An e-reader added by this signed-in user: a catalog client (Basic), and a KOReader
        // client with its key (the md5 of the device password).
        public async Task<(HttpClient Opds, HttpClient KoReader, string Key)> AddEReaderAsync(HttpClient app, string username)
        {
            HttpResponseMessage added = await app.PostAsJsonAsync("/api/devices/v1/ereaders", new { name = "Kobo" }, Cancel);
            string password = (await ReadJson(added)).GetProperty("password").GetString();
            HttpClient opds = _server.CreateClient(useCookies: false);
            opds.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}")));
            string key = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(password)));
            return (opds, _server.CreateClient(useCookies: false), key);
        }

        public long EditionOf(long book)
        {
            return Ids($"SELECT id FROM edition WHERE book_id = {book}").Single();
        }

        public long FileOf(long book)
        {
            return Ids($"SELECT f.id FROM file f JOIN edition e ON e.id = f.edition_id WHERE e.book_id = {book}").Single();
        }

        public long Scalar(string sql)
        {
            using SqliteConnection connection = _server.ConnectionManager.CreateConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            return (long)command.ExecuteScalar();
        }

        public string Text(string sql)
        {
            using SqliteConnection connection = _server.ConnectionManager.CreateConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            return (string)command.ExecuteScalar();
        }

        private long[] Ids(string sql)
        {
            using SqliteConnection connection = _server.ConnectionManager.CreateConnection();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            List<long> ids = new List<long>();
            using SqliteDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                ids.Add(reader.GetInt64(0));
            }
            Assert.NotEmpty(ids);
            return ids.ToArray();
        }
    }
}

using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Armaria.IntegrationTests;

// Uploading into a library: the write check, a file sent in pieces into the library's own
// .armaria-uploads folder, Cancel, what the arrived file is and where it would go, and Add.
// Real folders on disk.
public sealed class UploadsApiTests
{
    private const string Staging = ".armaria-uploads";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OnlyUsersWhoMayUpload_ReachIt()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = await AddLibrary(server, "Books", "books");
        long id = await AddUser(server, "reader", "reader-password");
        HttpClient reader = await SignIn(server, "reader", "reader-password");

        await AssertProblem(await reader.PostAsJsonAsync("/api/uploads/v1/check", new { libraryId = library }, Cancel),
            HttpStatusCode.Forbidden, "forbidden");
        await AssertProblem(await reader.PostAsJsonAsync("/api/uploads/v1", new { libraryId = library, fileName = "Dune.epub", size = 3 }, Cancel),
            HttpStatusCode.Forbidden, "forbidden");
        await AssertProblem(await server.CreateClient().PostAsJsonAsync("/api/uploads/v1/check", new { libraryId = library }, Cancel),
            HttpStatusCode.Unauthorized, "not-signed-in");
        Assert.False(Directory.Exists(Path.Combine(server.LibraryRoot, "Books", Staging)));

        (await server.Client.PutAsJsonAsync($"/api/users/v1/{id}", new { username = "reader", role = "user", canUpload = true }, Cancel))
            .EnsureSuccessStatusCode();

        HttpResponseMessage check = await reader.PostAsJsonAsync("/api/uploads/v1/check", new { libraryId = library }, Cancel);
        Assert.Equal(HttpStatusCode.OK, check.StatusCode);
        Assert.True((await ReadJson(check)).GetProperty("writable").GetBoolean());
    }

    [Fact]
    public async Task Check_TriesARealWrite_AndLeavesOnlyTheEmptyHiddenFolder()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = await AddLibrary(server, "Books", "books");
        string root = Path.Combine(server.LibraryRoot, "Books");

        JsonElement check = await ReadJson(await server.Client.PostAsJsonAsync("/api/uploads/v1/check", new { libraryId = library }, Cancel));

        Assert.True(check.GetProperty("writable").GetBoolean());
        Assert.Equal(JsonValueKind.Null, check.GetProperty("reason").ValueKind);
        Assert.Equal(new[] { Path.Combine(root, Staging) }, Directory.GetFileSystemEntries(root));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(root, Staging)));
        await AssertProblem(await server.Client.PostAsJsonAsync("/api/uploads/v1/check", new { libraryId = 999 }, Cancel),
            HttpStatusCode.NotFound, "not-found");
    }

    [Fact]
    public async Task Check_ForABook_SaysWhenItsFileIsLoose_BeforeAnythingIsWritten()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string root = Path.Combine(server.LibraryRoot, "Books");
        SampleFiles.Epub(Path.Combine(root, "Frank Herbert", "Dune", "Dune.epub"), new SampleFiles.Book { Title = "Dune", Author = "Frank Herbert" });
        SampleFiles.Epub(Path.Combine(root, "Neuromancer.epub"), new SampleFiles.Book { Title = "Neuromancer", Author = "William Gibson" });
        long library = await AddLibrary(server, "Books", "books");
        await WaitForScan(server, library);
        long dune = Scalar(server, "SELECT id FROM book WHERE title = 'Dune'");
        long neuromancer = Scalar(server, "SELECT id FROM book WHERE title = 'Neuromancer'");

        JsonElement loose = await ReadJson(await server.Client.PostAsJsonAsync("/api/uploads/v1/check", new { libraryId = library, bookId = neuromancer }, Cancel));

        Assert.False(loose.GetProperty("writable").GetBoolean());
        Assert.Equal("loose-book", loose.GetProperty("reason").GetString());
        Assert.Contains("Move the file to Neuromancer/Neuromancer.epub", loose.GetProperty("message").GetString());
        Assert.False(Directory.Exists(Path.Combine(root, Staging)));

        JsonElement own = await ReadJson(await server.Client.PostAsJsonAsync("/api/uploads/v1/check", new { libraryId = library, bookId = dune }, Cancel));
        Assert.True(own.GetProperty("writable").GetBoolean());
        await AssertProblem(await server.Client.PostAsJsonAsync("/api/uploads/v1/check", new { libraryId = library, bookId = 999 }, Cancel),
            HttpStatusCode.NotFound, "not-found");
    }

    // A folder the server's user may read but not write, as a share can be. (A folder mounted
    // read-only answers "read-only" the same way; a test can't mount one.)
    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Check_AFolderTheServerCantWrite_SaysSo_AndAnUploadCantStart()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() || Environment.UserName == "root", "Needs Unix file permissions, and not root.");
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = await AddLibrary(server, "Books", "books");
        string root = Path.Combine(server.LibraryRoot, "Books");
        File.SetUnixFileMode(root, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            JsonElement check = await ReadJson(await server.Client.PostAsJsonAsync("/api/uploads/v1/check", new { libraryId = library }, Cancel));

            Assert.False(check.GetProperty("writable").GetBoolean());
            Assert.Equal("not-allowed", check.GetProperty("reason").GetString());
            Assert.StartsWith("Armaria isn’t allowed to write to its folder.", check.GetProperty("message").GetString());
            await AssertProblem(await server.Client.PostAsJsonAsync("/api/uploads/v1", new { libraryId = library, fileName = "Dune.epub", size = 3 }, Cancel),
                HttpStatusCode.Conflict, "library-not-writable");
            Assert.Empty(Directory.GetFileSystemEntries(root));
        }
        finally
        {
            File.SetUnixFileMode(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public async Task AFile_ArrivesInPieces_InTheLibrarysHiddenFolder_AndCancelDeletesIt()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = await AddLibrary(server, "Books", "books");
        string root = Path.Combine(server.LibraryRoot, "Books");

        HttpResponseMessage started = await server.Client.PostAsJsonAsync("/api/uploads/v1",
            new { libraryId = library, fileName = "Dune.epub", size = 5 }, Cancel);
        Assert.Equal(HttpStatusCode.Created, started.StatusCode);
        JsonElement upload = await ReadJson(started);
        string id = upload.GetProperty("id").GetString();
        Assert.Equal($"/api/uploads/v1/{id}", started.Headers.Location?.OriginalString);
        Assert.Equal("Dune.epub", upload.GetProperty("fileName").GetString());
        Assert.Equal(0, upload.GetProperty("received").GetInt64());
        Assert.Equal(8 * 1024 * 1024, upload.GetProperty("pieceSize").GetInt32());
        string staged = Path.Combine(root, Staging, id + ".part");
        Assert.Empty(await File.ReadAllBytesAsync(staged, Cancel));

        JsonElement first = await ReadJson(await Send(server.Client, id, 0, 1, 2, 3));
        Assert.Equal(3, first.GetProperty("received").GetInt64());
        // The same piece again, as after a lost answer: nothing is written twice.
        Assert.Equal(3, (await ReadJson(await Send(server.Client, id, 0, 1, 2, 3))).GetProperty("received").GetInt64());
        await AssertProblem(await Send(server.Client, id, 4, 5), HttpStatusCode.Conflict, "wrong-offset");
        await AssertProblem(await Send(server.Client, id, 3, 4, 5, 6), HttpStatusCode.RequestEntityTooLarge, "piece-too-large");
        Assert.Equal(5, (await ReadJson(await Send(server.Client, id, 3, 4, 5))).GetProperty("received").GetInt64());

        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, await File.ReadAllBytesAsync(staged, Cancel));
        Assert.Equal(5, (await ReadJson(await server.Client.GetAsync($"/api/uploads/v1/{id}", Cancel))).GetProperty("received").GetInt64());
        // Nothing of it is in the library itself.
        Assert.Equal(new[] { Path.Combine(root, Staging) }, Directory.GetFileSystemEntries(root));

        Assert.Equal(HttpStatusCode.NoContent, (await server.Client.DeleteAsync($"/api/uploads/v1/{id}", Cancel)).StatusCode);
        Assert.False(File.Exists(staged));
        await AssertProblem(await server.Client.GetAsync($"/api/uploads/v1/{id}", Cancel), HttpStatusCode.NotFound, "not-found");
        await AssertProblem(await server.Client.DeleteAsync($"/api/uploads/v1/{id}", Cancel), HttpStatusCode.NotFound, "not-found");
    }

    [Fact]
    public async Task AnUpload_IsOnlyItsOwnUsers_AndADeviceHasOneAtATime()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = await AddLibrary(server, "Books", "books");
        string root = Path.Combine(server.LibraryRoot, "Books");
        await AddUser(server, "other", "other-password", canUpload: true);
        HttpClient other = await SignIn(server, "other", "other-password");
        string first = await Start(server.Client, library, "Dune.epub", 5);

        await AssertProblem(await other.GetAsync($"/api/uploads/v1/{first}", Cancel), HttpStatusCode.NotFound, "not-found");
        await AssertProblem(await Send(other, first, 0, 1), HttpStatusCode.NotFound, "not-found");
        await AssertProblem(await other.DeleteAsync($"/api/uploads/v1/{first}", Cancel), HttpStatusCode.NotFound, "not-found");

        string theirs = await Start(other, library, "Emma.epub", 5);
        string second = await Start(server.Client, library, "Emma.epub", 5);

        await AssertProblem(await server.Client.GetAsync($"/api/uploads/v1/{first}", Cancel), HttpStatusCode.NotFound, "not-found");
        Assert.False(File.Exists(Path.Combine(root, Staging, first + ".part")));
        Assert.True(File.Exists(Path.Combine(root, Staging, second + ".part")));
        Assert.True(File.Exists(Path.Combine(root, Staging, theirs + ".part")));
    }

    [Fact]
    public async Task Start_RefusesWhatTheLibraryCantTake()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long books = await AddLibrary(server, "Books", "books");
        long comics = await AddLibrary(server, "Comics", "comics");

        await AssertProblem(await TryStart(server.Client, books, "Akira v01.cbz", 5), HttpStatusCode.BadRequest, "wrong-format");
        await AssertProblem(await TryStart(server.Client, comics, "Dune.mobi", 5), HttpStatusCode.BadRequest, "wrong-format");
        await AssertProblem(await TryStart(server.Client, books, "notes.txt", 5), HttpStatusCode.BadRequest, "wrong-format");
        await AssertProblem(await TryStart(server.Client, books, "../Dune.epub", 5), HttpStatusCode.BadRequest, "invalid-file-name");
        await AssertProblem(await TryStart(server.Client, books, "Dune.epub", 0), HttpStatusCode.BadRequest, "invalid-size");
        await AssertProblem(await TryStart(server.Client, books, "Dune.epub", 1024L * 1024 * 1024 + 1), HttpStatusCode.BadRequest, "invalid-size");
        await AssertProblem(await TryStart(server.Client, 999, "Dune.epub", 5), HttpStatusCode.NotFound, "not-found");
        Assert.Equal(HttpStatusCode.Created, (await TryStart(server.Client, comics, "Akira v01.cbz", 1024L * 1024 * 1024)).StatusCode);
    }

    [Fact]
    public async Task APieceOverThePieceSize_IsRefusedBeforeItsRead()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = await AddLibrary(server, "Books", "books");
        string id = await Start(server.Client, library, "Dune.epub", 20L * 1024 * 1024);

        await AssertProblem(await Send(server.Client, id, 0, new byte[8 * 1024 * 1024 + 1]), HttpStatusCode.RequestEntityTooLarge, "piece-too-large");
        JsonElement whole = await ReadJson(await Send(server.Client, id, 0, new byte[8 * 1024 * 1024]));

        Assert.Equal(8L * 1024 * 1024, whole.GetProperty("received").GetInt64());
    }

    [Fact]
    public async Task AnArrivedBook_IsReadAndPreviewed_AndNothingMovesYet()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string root = Path.Combine(server.LibraryRoot, "Books");
        SampleFiles.Book dune = new SampleFiles.Book { Title = "Dune", Author = "Frank Herbert", Series = "Dune Chronicles", SeriesPosition = 1 };
        SampleFiles.Epub(Path.Combine(root, "Frank Herbert", "Dune", "Dune.epub"), dune);
        long library = await AddLibrary(server, "Books", "books");
        await WaitForScan(server, library);
        long bookId = (await ReadJson(await server.Client.GetAsync($"/api/books/v1?libraryId={library}", Cancel))).GetProperty("books")[0].GetProperty("id").GetInt64();
        byte[] azw3 = await File.ReadAllBytesAsync(SampleFiles.Mobi(Path.Combine(server.TempRoot, "incoming", "dune.azw3"), dune, kf8: true), Cancel);

        string id = await Start(server.Client, library, "dune-kindle.azw3", azw3.Length);
        int half = azw3.Length / 2;
        (await Send(server.Client, id, 0, azw3[..half])).EnsureSuccessStatusCode();
        await AssertProblem(await Preview(server.Client, id, new { }), HttpStatusCode.Conflict, "upload-incomplete");
        await AssertProblem(await server.Client.GetAsync($"/api/uploads/v1/{id}/cover", Cancel), HttpStatusCode.NotFound, "not-found");
        (await Send(server.Client, id, half, azw3[half..])).EnsureSuccessStatusCode();

        // The file's own details, and what the library makes of them.
        JsonElement preview = await ReadJson(await Preview(server.Client, id, new { }));
        Assert.Equal("azw3", preview.GetProperty("format").GetString());
        JsonElement fields = preview.GetProperty("fields");
        Assert.Equal("Dune", fields.GetProperty("title").GetString());
        Assert.Equal("Frank Herbert", fields.GetProperty("authors")[0].GetString());
        Assert.Equal(0, fields.GetProperty("series").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, fields.GetProperty("edition").ValueKind);
        JsonElement outcome = preview.GetProperty("outcome");
        Assert.Equal("add", outcome.GetProperty("kind").GetString());
        Assert.Equal("another-format", outcome.GetProperty("code").GetString());
        Assert.Equal("Another format of Dune", outcome.GetProperty("title").GetString());
        Assert.Equal("Dune is in this library as an EPUB. This adds the AZW3.", outcome.GetProperty("detail").GetString());
        Assert.Equal("Frank Herbert/Dune/Dune.azw3", outcome.GetProperty("path").GetString());
        Assert.False(outcome.GetProperty("needsEdition").GetBoolean());
        Assert.Equal(bookId, outcome.GetProperty("book").GetProperty("id").GetInt64());
        Assert.Equal("Dune", outcome.GetProperty("book").GetProperty("title").GetString());

        // Its cover, small, for the signed-in uploader only.
        JsonElement cover = preview.GetProperty("cover");
        Assert.Equal($"/api/uploads/v1/{id}/cover", cover.GetProperty("url").GetString());
        Assert.Equal((300, 450), (cover.GetProperty("width").GetInt32(), cover.GetProperty("height").GetInt32()));
        HttpResponseMessage image = await server.Client.GetAsync(cover.GetProperty("url").GetString(), Cancel);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/jpeg", image.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", image.Headers.CacheControl?.ToString());
        Assert.Equal(new byte[] { 0xFF, 0xD8 }, (await image.Content.ReadAsByteArrayAsync(Cancel))[..2]);
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.CreateClient().GetAsync(cover.GetProperty("url").GetString(), Cancel)).StatusCode);

        // Edited fields are worked out again: another title is another book.
        JsonElement edited = await ReadJson(await Preview(server.Client, id, new
        {
            fields = new { title = " Children of Dune ", authors = new[] { "frank herbert", "" }, series = new[] { new { name = "Dune Chronicles", position = 3.0 } } },
        }));
        Assert.Equal("Children of Dune", edited.GetProperty("fields").GetProperty("title").GetString());
        Assert.Equal(1, edited.GetProperty("fields").GetProperty("authors").GetArrayLength());
        Assert.Equal(3, edited.GetProperty("fields").GetProperty("series")[0].GetProperty("position").GetDouble());
        Assert.Equal("new-book", edited.GetProperty("outcome").GetProperty("code").GetString());
        Assert.Equal("New book in Books", edited.GetProperty("outcome").GetProperty("title").GetString());
        // The author's folder is there already, and is used as it is.
        Assert.Equal("Frank Herbert/Children of Dune/Children of Dune.azw3", edited.GetProperty("outcome").GetProperty("path").GetString());
        Assert.Equal(JsonValueKind.Null, edited.GetProperty("outcome").GetProperty("book").ValueKind);

        // Meant for the book itself (Add a file on its page): its name, whatever is sent.
        JsonElement forBook = await ReadJson(await Preview(server.Client, id, new { bookId, fields = new { title = "Something else" } }));
        Assert.Equal("Dune", forBook.GetProperty("fields").GetProperty("title").GetString());
        Assert.Equal("another-format", forBook.GetProperty("outcome").GetProperty("code").GetString());
        await AssertProblem(await Preview(server.Client, id, new { bookId = 999 }), HttpStatusCode.NotFound, "book-not-found");

        await AssertProblem(await Preview(server.Client, id, new { fields = new { title = "Dune", kind = "tome" } }), HttpStatusCode.BadRequest, "invalid-fields");
        await AssertProblem(await Preview(server.Client, id, new { fields = new { title = new string('a', 501) } }), HttpStatusCode.BadRequest, "invalid-fields");

        // Somebody else's upload isn't there for them.
        await AddUser(server, "reader", "reader-password", canUpload: true);
        HttpClient reader = await SignIn(server, "reader", "reader-password");
        await AssertProblem(await Preview(reader, id, new { }), HttpStatusCode.NotFound, "not-found");
        await AssertProblem(await reader.GetAsync($"/api/uploads/v1/{id}/cover", Cancel), HttpStatusCode.NotFound, "not-found");

        // A preview changes nothing: the file is still staged, the library as it was.
        Assert.Equal(azw3, await File.ReadAllBytesAsync(Path.Combine(root, Staging, id + ".part"), Cancel));
        Assert.Equal(new[] { "Dune.epub" }, Directory.GetFiles(Path.Combine(root, "Frank Herbert", "Dune")).Select(Path.GetFileName));
        Assert.Equal(new[] { "Dune" }, Directory.GetDirectories(Path.Combine(root, "Frank Herbert")).Select(Path.GetFileName));

        // The very same file as one that's there has nothing to add.
        byte[] epub = await File.ReadAllBytesAsync(Path.Combine(root, "Frank Herbert", "Dune", "Dune.epub"), Cancel);
        string again = await Start(server.Client, library, "copy.epub", epub.Length);
        (await Send(server.Client, again, 0, epub)).EnsureSuccessStatusCode();
        JsonElement duplicate = (await ReadJson(await Preview(server.Client, again, new { }))).GetProperty("outcome");
        Assert.Equal(("stop", "duplicate", "Already in your library"),
            (duplicate.GetProperty("kind").GetString(), duplicate.GetProperty("code").GetString(), duplicate.GetProperty("title").GetString()));
        Assert.Equal(bookId, duplicate.GetProperty("book").GetProperty("id").GetInt64());
        Assert.Equal(JsonValueKind.Null, duplicate.GetProperty("path").ValueKind);
        // The first upload was this device's: starting another ended it.
        await AssertProblem(await Preview(server.Client, id, new { }), HttpStatusCode.NotFound, "not-found");
    }

    [Fact]
    public async Task AnArrivedComic_IsPlacedByTheNamingConvention()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = await AddLibrary(server, "Comics", "comics");
        byte[] comic = await File.ReadAllBytesAsync(SampleFiles.Comic(Path.Combine(server.TempRoot, "incoming", "lighthouse.cbz")), Cancel);
        string id = await Start(server.Client, library, "lighthouse_scan.cbz", comic.Length);
        (await Send(server.Client, id, 0, comic)).EnsureSuccessStatusCode();

        // Nothing in the name: ComicInfo's series and number.
        JsonElement preview = await ReadJson(await Preview(server.Client, id, new { }));
        Assert.Equal("cbz", preview.GetProperty("format").GetString());
        JsonElement fields = preview.GetProperty("fields");
        Assert.Equal(("Harbor Lights", "volume", "1"),
            (fields.GetProperty("comicSeries").GetString(), fields.GetProperty("kind").GetString(), fields.GetProperty("number").GetString()));
        JsonElement outcome = preview.GetProperty("outcome");
        Assert.Equal(("add", "new-series", "New series: Harbor Lights, volume 1", "Harbor Lights/Harbor Lights v01.cbz"),
            (outcome.GetProperty("kind").GetString(), outcome.GetProperty("code").GetString(), outcome.GetProperty("title").GetString(),
                outcome.GetProperty("path").GetString()));
        Assert.Equal(300, preview.GetProperty("cover").GetProperty("width").GetInt32());

        JsonElement issue = await ReadJson(await Preview(server.Client, id, new
        {
            fields = new { comicSeries = "Harbor: Lights", kind = "issue", number = "12", edition = "Color" },
        }));
        Assert.Equal("Harbor Lights/Harbor Lights #012 - Color.cbz", issue.GetProperty("outcome").GetProperty("path").GetString());
        Assert.Equal("New series: Harbor Lights, issue 12", issue.GetProperty("outcome").GetProperty("title").GetString());
        Assert.True(issue.GetProperty("outcome").GetProperty("needsEdition").GetBoolean());

        JsonElement asked = await ReadJson(await Preview(server.Client, id, new { fields = new { comicSeries = "Harbor Lights", kind = "chapter" } }));
        Assert.Equal(("ask", "needs-number"), (asked.GetProperty("outcome").GetProperty("kind").GetString(), asked.GetProperty("outcome").GetProperty("code").GetString()));

        // A book isn't a comic, whatever it's called.
        byte[] pdfNamed = await File.ReadAllBytesAsync(SampleFiles.Epub(Path.Combine(server.TempRoot, "incoming", "book.epub"),
            new SampleFiles.Book { Title = "Dune", Author = "Frank Herbert" }), Cancel);
        string wrong = await Start(server.Client, library, "book.pdf", pdfNamed.Length);
        (await Send(server.Client, wrong, 0, pdfNamed)).EnsureSuccessStatusCode();
        JsonElement refused = (await ReadJson(await Preview(server.Client, wrong, new { }))).GetProperty("outcome");
        Assert.Equal(("stop", "cant-add", "Can’t be added", "Not a comic EPUB: the page 'OEBPS/ch1.xhtml' has no picture. EPUB books belong in a Books library."),
            (refused.GetProperty("kind").GetString(), refused.GetProperty("code").GetString(), refused.GetProperty("title").GetString(),
                refused.GetProperty("detail").GetString()));
    }

    [Fact]
    public async Task Add_MovesTheFileIntoPlace_AndTheBookIsThereAtOnce()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string root = Path.Combine(server.LibraryRoot, "Books");
        SampleFiles.Book dune = new SampleFiles.Book { Title = "Dune", Author = "Frank Herbert" };
        SampleFiles.Epub(Path.Combine(root, "Frank Herbert", "Dune", "Dune.epub"), dune);
        long library = await AddLibrary(server, "Books", "books");
        await WaitForScan(server, library);
        long uploader = await AddUser(server, "reader", "reader-password", canUpload: true);
        HttpClient reader = await SignIn(server, "reader", "reader-password");

        // A new book, with what the uploader typed.
        byte[] epub = await File.ReadAllBytesAsync(SampleFiles.Epub(Path.Combine(server.TempRoot, "incoming", "x.epub"),
            new SampleFiles.Book { Title = "children of dune (retail)", Author = "Frank Herbert", Isbn = "9780441104024" }), Cancel);
        string id = await Start(reader, library, "children.epub", epub.Length);
        (await Send(reader, id, 0, epub)).EnsureSuccessStatusCode();
        var typed = new
        {
            fields = new { title = "Children of Dune", authors = new[] { "Frank Herbert" }, series = new[] { new { name = "Dune Chronicles", position = 3.0 } } },
        };
        HttpResponseMessage response = await reader.PostAsJsonAsync($"/api/uploads/v1/{id}/add", typed, Cancel);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement added = await ReadJson(response);
        long bookId = added.GetProperty("bookId").GetInt64();
        Assert.Equal("Children of Dune", added.GetProperty("title").GetString());
        Assert.Equal("Frank Herbert/Children of Dune/Children of Dune.epub", added.GetProperty("path").GetString());
        Assert.Equal(epub, await File.ReadAllBytesAsync(Path.Combine(root, "Frank Herbert", "Children of Dune", "Children of Dune.epub"), Cancel));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(root, Staging)));
        // The upload is over.
        await AssertProblem(await reader.GetAsync($"/api/uploads/v1/{id}", Cancel), HttpStatusCode.NotFound, "not-found");
        await AssertProblem(await reader.PostAsJsonAsync($"/api/uploads/v1/{id}/add", typed, Cancel), HttpStatusCode.NotFound, "not-found");

        // In the library at once, for everyone, with no scan.
        JsonElement book = await ReadJson(await server.Client.GetAsync($"/api/books/v1/{bookId}", Cancel));
        Assert.Equal("Children of Dune", book.GetProperty("title").GetString());
        JsonElement list = await ReadJson(await server.Client.GetAsync($"/api/books/v1?libraryId={library}", Cancel));
        Assert.Equal(2, list.GetProperty("books").GetArrayLength());
        Assert.Equal((uploader, "Dune Chronicles"), (Scalar(server, "SELECT uploaded_by_user_id FROM stored_file WHERE relative_path LIKE '%Children%'"),
            Text(server, "SELECT s.name FROM book_series bs JOIN series s ON s.id = bs.series_id")));

        // Another format of the book that was there.
        byte[] azw3 = await File.ReadAllBytesAsync(SampleFiles.Mobi(Path.Combine(server.TempRoot, "incoming", "dune.azw3"), dune, kf8: true), Cancel);
        string second = await Start(reader, library, "dune.azw3", azw3.Length);
        (await Send(reader, second, 0, azw3)).EnsureSuccessStatusCode();
        JsonElement joined = await ReadJson(await reader.PostAsJsonAsync($"/api/uploads/v1/{second}/add", new { }, Cancel));
        Assert.Equal(("Dune", "Frank Herbert/Dune/Dune.azw3"), (joined.GetProperty("title").GetString(), joined.GetProperty("path").GetString()));
        Assert.Equal(new[] { "Dune.azw3", "Dune.epub" }, Directory.GetFiles(Path.Combine(root, "Frank Herbert", "Dune")).Select(Path.GetFileName).Order());

        // The same format again adds nothing until it has an edition name.
        byte[] again = await File.ReadAllBytesAsync(SampleFiles.Mobi(Path.Combine(server.TempRoot, "incoming", "dune2.azw3"),
            new SampleFiles.Book { Title = "Dune", Author = "Frank Herbert", CoverWidth = 0 }, kf8: true), Cancel);
        string third = await Start(reader, library, "dune2.azw3", again.Length);
        (await Send(reader, third, 0, again)).EnsureSuccessStatusCode();
        await AssertProblem(await reader.PostAsJsonAsync($"/api/uploads/v1/{third}/add", new { }, Cancel), HttpStatusCode.Conflict, "not-addable");
        Assert.Single(Directory.GetFileSystemEntries(Path.Combine(root, Staging)));
        (await reader.PostAsJsonAsync($"/api/uploads/v1/{third}/add", new { fields = new { title = "Dune", authors = new[] { "Frank Herbert" }, edition = "Second" } }, Cancel))
            .EnsureSuccessStatusCode();
        Assert.True(File.Exists(Path.Combine(root, "Frank Herbert", "Dune", "Dune - Second.azw3")));

        // A scan afterwards finds everything where it expects it.
        long before = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        (await server.Client.PostAsync($"/api/libraries/v1/{library}/scan", null, Cancel)).EnsureSuccessStatusCode();
        JsonElement summary = (await WaitForScan(server, library, before)).GetProperty("lastScan");
        Assert.Equal((0, 0, 0, 0, 0), (summary.GetProperty("added").GetInt32(), summary.GetProperty("changed").GetInt32(),
            summary.GetProperty("moved").GetInt32(), summary.GetProperty("regrouped").GetInt32(), summary.GetProperty("nowMissing").GetInt32()));
        Assert.Equal(3, Scalar(server, "SELECT COUNT(*) FROM stored_file WHERE uploaded_by_user_id IS NOT NULL"));
        Assert.Equal(2, Scalar(server, "SELECT COUNT(*) FROM book"));

        // Reading the log through the API flushes it first.
        JsonElement files = await ReadJson(await server.Client.GetAsync("/api/logs/v1", Cancel));
        string log = await server.Client.GetStringAsync($"/api/logs/v1/{files.GetProperty("files")[0].GetProperty("name").GetString()}", Cancel);
        Assert.Contains("reader uploaded \"Children of Dune\" (EPUB, ", log);
        Assert.Contains(") to Books, saved as Frank Herbert/Children of Dune/Children of Dune.epub", log);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Add_WhenTheFolderCantBeWritten_SaysSo_AndKeepsTheUpload()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = await AddLibrary(server, "Comics", "comics");
        string root = Path.Combine(server.LibraryRoot, "Comics");
        byte[] comic = await File.ReadAllBytesAsync(SampleFiles.Comic(Path.Combine(server.TempRoot, "incoming", "lighthouse.cbz")), Cancel);
        string id = await Start(server.Client, library, "Harbor Lights v01.cbz", comic.Length);
        (await Send(server.Client, id, 0, comic)).EnsureSuccessStatusCode();

        // The library's own folder turns read-only after the upload: no series folder can be made.
        File.SetUnixFileMode(root, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            HttpResponseMessage refused = await server.Client.PostAsJsonAsync($"/api/uploads/v1/{id}/add", new { }, Cancel);
            await AssertProblem(refused, HttpStatusCode.Conflict, "library-not-writable");
            Assert.True(File.Exists(Path.Combine(root, Staging, id + ".part")));
        }
        finally
        {
            File.SetUnixFileMode(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        JsonElement added = await ReadJson(await server.Client.PostAsJsonAsync($"/api/uploads/v1/{id}/add", new { }, Cancel));
        Assert.Equal("Harbor Lights/Harbor Lights v01.cbz", added.GetProperty("path").GetString());
        Assert.Equal(comic.Length, new FileInfo(Path.Combine(root, "Harbor Lights", "Harbor Lights v01.cbz")).Length);
        Assert.Equal("Harbor Lights", Text(server, "SELECT name FROM series"));
    }

    private static long Scalar(ServerFixture server, string sql)
    {
        return long.Parse(Text(server, sql), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string Text(ServerFixture server, string sql)
    {
        using Microsoft.Data.Sqlite.SqliteConnection connection = server.ConnectionManager.CreateConnection();
        using Microsoft.Data.Sqlite.SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static Task<HttpResponseMessage> Preview(HttpClient client, string id, object body)
    {
        return client.PostAsJsonAsync($"/api/uploads/v1/{id}/preview", body, Cancel);
    }

    // The scan a new library starts with, or one that finished after the given time.
    private static async Task<JsonElement> WaitForScan(ServerFixture server, long library, long finishedAfter = 0)
    {
        JsonElement status = default;
        bool done = false;
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        while (!done && DateTime.UtcNow < deadline)
        {
            status = await ReadJson(await server.Client.GetAsync($"/api/libraries/v1/{library}/scan", Cancel));
            done = status.GetProperty("state").GetString() == "idle" && status.GetProperty("lastScan").ValueKind == JsonValueKind.Object
                && status.GetProperty("lastScan").GetProperty("finishedAt").GetInt64() > finishedAfter;
            if (!done)
            {
                await Task.Delay(50, Cancel);
            }
        }
        Assert.True(done, "The scan didn't finish in time.");
        return status;
    }

    private static async Task<long> AddLibrary(ServerFixture server, string name, string type)
    {
        string path = Path.Combine(server.LibraryRoot, name);
        Directory.CreateDirectory(path);
        HttpResponseMessage created = await server.Client.PostAsJsonAsync("/api/libraries/v1", new { name, rootPath = path, type }, Cancel);
        created.EnsureSuccessStatusCode();
        return (await ReadJson(created)).GetProperty("id").GetInt64();
    }

    private static async Task<long> AddUser(ServerFixture server, string username, string password, bool canUpload = false)
    {
        HttpResponseMessage added = await server.Client.PostAsJsonAsync("/api/users/v1",
            new { username, password, role = "user", canUpload }, Cancel);
        added.EnsureSuccessStatusCode();
        return (await ReadJson(added)).GetProperty("id").GetInt64();
    }

    private static async Task<HttpClient> SignIn(ServerFixture server, string username, string password)
    {
        HttpClient client = server.CreateClient();
        (await client.PostAsJsonAsync("/api/sessions/v1", new { username, password, installId = $"{username}-phone" }, Cancel))
            .EnsureSuccessStatusCode();
        return client;
    }

    private static Task<HttpResponseMessage> TryStart(HttpClient client, long libraryId, string fileName, long size)
    {
        return client.PostAsJsonAsync("/api/uploads/v1", new { libraryId, fileName, size }, Cancel);
    }

    private static async Task<string> Start(HttpClient client, long libraryId, string fileName, long size)
    {
        HttpResponseMessage started = await TryStart(client, libraryId, fileName, size);
        started.EnsureSuccessStatusCode();
        return (await ReadJson(started)).GetProperty("id").GetString();
    }

    private static Task<HttpResponseMessage> Send(HttpClient client, string id, long offset, params byte[] piece)
    {
        ByteArrayContent content = new ByteArrayContent(piece);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        return client.PutAsync($"/api/uploads/v1/{id}/content?offset={offset}", content, Cancel);
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response)
    {
        string body = await response.Content.ReadAsStringAsync(Cancel);
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await ReadJson(response)).GetProperty("code").GetString());
    }
}

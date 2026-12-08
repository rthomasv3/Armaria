using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.Server.Storage;
using Armaria.Server.Formats;
using Xunit;

namespace Armaria.IntegrationTests;

// A library of every supported kind of file through the real import (one new book per file;
// grouping is the scanner's job), then read back through the API as a signed-in user.
public sealed class ImportTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EveryKindOfFile_ImportsAndListsThroughTheApi()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string root = Path.Combine(server.LibraryRoot, "Import");
        // A small cover (never upscaled) in all three Kindle and EPUB copies of one book.
        SampleFiles.Book pride = new SampleFiles.Book { Title = "Pride and Prejudice", Author = "Jane Austen", AuthorSort = "Austen, Jane", CoverWidth = 265 };
        SampleFiles.Epub(Path.Combine(root, "epub", "Pride and Prejudice.epub"), pride);
        SampleFiles.Mobi(Path.Combine(root, "azw3", "Pride and Prejudice.azw3"), pride, kf8: true);
        SampleFiles.Mobi(Path.Combine(root, "mobi", "Pride and Prejudice.mobi"), pride, kf8: false);
        SampleFiles.Epub(Path.Combine(root, "epub", "A Study in Scarlet.epub"), new SampleFiles.Book
        {
            Title = "A Study in Scarlet", Author = "Arthur Conan Doyle", Series = "Sherlock Holmes", SeriesPosition = 1, Chapters = 14,
        });
        // A large cover, and no sort name of its own.
        SampleFiles.Epub(Path.Combine(root, "epub", "The Time Machine.epub"), new SampleFiles.Book
        {
            Title = "The Time Machine", Author = "H. G. Wells", CoverWidth = 1000,
        });
        SampleFiles.Pdf(Path.Combine(root, "pdf", "Field Notes.pdf"), "Field Notes", "Ada Lovelace");
        SampleFiles.Pdf(Path.Combine(root, "pdf", "Sketches.pdf"), "Sketches", null);
        SampleFiles.LockedPdf(Path.Combine(root, "pdf", "Field Notes (locked).pdf"), "Field Notes");
        SampleFiles.Comic(Path.Combine(root, "cbz", "Harbor Lights v01.cbz"));
        LibraryData library = new LibraryData { Name = "Import", RootPath = root, Type = LibraryType.Books };
        new LibraryRepository(server.ConnectionManager).Add(library);
        ImportService import = NewImportService(server);

        Dictionary<string, ImportStatus> statuses = new Dictionary<string, ImportStatus>();
        foreach (string path in Directory.GetFiles(root, "*", SearchOption.AllDirectories).Order())
        {
            string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            statuses[relative] = import.ImportFile(new ImportRequest { Library = library, RelativePath = relative }).Status;
        }

        Assert.Equal(ImportStatus.Protected, statuses["pdf/Field Notes (locked).pdf"]);
        Assert.Equal(ImportStatus.Imported, statuses["cbz/Harbor Lights v01.cbz"]);
        Assert.Equal(8, statuses.Values.Count(s => s == ImportStatus.Imported));
        await server.WaitForCoversAsync();

        JsonElement books = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1?libraryId={library.Id}", Cancel))
            .RootElement.GetProperty("books");
        Assert.Equal(8, books.GetArrayLength());

        // Ordered by sort title, which skips a leading article: "A Study in Scarlet" sorts
        // under S, "The Time Machine" under T.
        List<string> titles = books.EnumerateArray().Select(b => b.GetProperty("title").GetString()).ToList();
        Assert.True(titles.IndexOf("Sketches") < titles.IndexOf("A Study in Scarlet"), string.Join(", ", titles));
        Assert.True(titles.IndexOf("Pride and Prejudice") < titles.IndexOf("The Time Machine"), string.Join(", ", titles));
        Assert.True(titles.IndexOf("Sketches") < titles.IndexOf("The Time Machine"), string.Join(", ", titles));

        JsonElement study = books.EnumerateArray().First(b => b.GetProperty("title").GetString() == "A Study in Scarlet");
        Assert.Equal("Arthur Conan Doyle", study.GetProperty("authors")[0].GetString());
        Assert.Equal("Sherlock Holmes", study.GetProperty("series")[0].GetProperty("name").GetString());
        Assert.Equal(1, study.GetProperty("series")[0].GetProperty("position").GetDouble());

        // Shared rows: three copies of Pride and Prejudice, one person.
        Assert.Equal("1", Query(server, "SELECT COUNT(*) FROM person WHERE name = 'Jane Austen'"));
        Assert.Equal("Austen, Jane", Query(server, "SELECT sort_name FROM person WHERE name = 'Jane Austen'"));
        Assert.Equal("Wells, H. G.", Query(server, "SELECT sort_name FROM person WHERE name = 'H. G. Wells'"));
        Assert.Equal("14", Query(server, "SELECT COUNT(*) FROM stored_file_resource r JOIN stored_file s ON s.id = r.stored_file_id WHERE s.relative_path = 'epub/A Study in Scarlet.epub'"));
        string studyPath = Path.Combine(root, "epub", "A Study in Scarlet.epub");
        using (FileStream file = File.OpenRead(studyPath))
        {
            Assert.Equal(FileHasher.KoreaderPartialMd5(file), Query(server, "SELECT koreader_md5 FROM stored_file WHERE relative_path = 'epub/A Study in Scarlet.epub'"));
        }
        Assert.Equal($"{SampleFiles.ComicPages}", Query(server, "SELECT COUNT(*) FROM stored_file_resource r JOIN stored_file s ON s.id = r.stored_file_id WHERE s.relative_path = 'cbz/Harbor Lights v01.cbz'"));
        Assert.Equal("rtl", Query(server, "SELECT reading_direction FROM book WHERE title = 'The Lighthouse (sample)'"));
        Assert.Equal($"{SampleFiles.DoublePages.Length}", Query(server, "SELECT SUM(double_page) FROM stored_file_resource r JOIN stored_file s ON s.id = r.stored_file_id WHERE s.relative_path LIKE 'cbz/%'"));
        Assert.Contains("Fantasy", Query(server, "SELECT group_concat(name) FROM genre"));
        Assert.Contains("Dark Fantasy", Query(server, "SELECT group_concat(name) FROM tag"));

        // Covers: every EPUB, MOBI, AZW3 and CBZ has one; PDFs never do.
        foreach (JsonElement book in books.EnumerateArray())
        {
            string title = book.GetProperty("title").GetString();
            bool isPdf = title is "Field Notes" or "Sketches";
            Assert.True(book.GetProperty("coverUrl").ValueKind == (isPdf ? JsonValueKind.Null : JsonValueKind.String), title);
        }

        // Fetched without signing in, cached forever, 300 and 600 px wide (The Time Machine's
        // embedded cover is 1000 px wide).
        string url = books.EnumerateArray().First(b => b.GetProperty("title").GetString() == "The Time Machine").GetProperty("coverUrl").GetString();
        using HttpClient anonymous = server.CreateClient(useCookies: false);
        HttpResponseMessage small = await anonymous.GetAsync(url, Cancel);
        Assert.Equal(System.Net.HttpStatusCode.OK, small.StatusCode);
        Assert.Equal("image/jpeg", small.Content.Headers.ContentType?.MediaType);
        Assert.Equal("public, max-age=31536000, immutable", small.Headers.CacheControl?.ToString());
        Assert.Equal(300, JpegWidth(await small.Content.ReadAsByteArrayAsync(Cancel)));
        HttpResponseMessage medium = await anonymous.GetAsync(url.Replace("-300.jpg", "-600.jpg"), Cancel);
        Assert.Equal(600, JpegWidth(await medium.Content.ReadAsByteArrayAsync(Cancel)));
        Assert.Equal(System.Net.HttpStatusCode.OK, (await anonymous.GetAsync(url.Replace("-300.jpg", ".jpg"), Cancel)).StatusCode);

        // The small Pride and Prejudice cover (265 px) is never upscaled.
        string prideUrl = books.EnumerateArray().First(b => b.GetProperty("title").GetString() == "Pride and Prejudice").GetProperty("coverUrl").GetString();
        Assert.Equal(265, JpegWidth(await anonymous.GetByteArrayAsync(prideUrl.Replace("-300.jpg", "-600.jpg"), Cancel)));
    }

    [Theory]
    [InlineData("/covers/0123456789abcdef0123456789abcdef.jpg")]
    [InlineData("/covers/not-a-cover.jpg")]
    [InlineData("/covers/..%2F..%2Farmaria.db")]
    public async Task UnknownCover_Is404(string path)
    {
        using ServerFixture server = new ServerFixture();

        HttpResponseMessage response = await server.Client.GetAsync(path, Cancel);

        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(response.Headers.CacheControl);
    }

    // Imports queue their covers on the server's own cover worker.
    private static ImportService NewImportService(ServerFixture server)
    {
        FileSystem fileSystem = new FileSystem();
        CoverService covers = new CoverService(fileSystem, new Armaria.Server.ServerConfig { DataDirectory = server.DataDirectory },
            new CoverRepository(server.ConnectionManager), System.TimeProvider.System);
        return new ImportService(new ImportRepository(server.ConnectionManager), fileSystem, covers,
            server.Services.GetRequiredService<CoverWorker>());
    }

    // Width from the JPEG's start-of-frame marker.
    private static int JpegWidth(byte[] jpeg)
    {
        int i = 2;
        while (i < jpeg.Length - 9)
        {
            if (jpeg[i] != 0xFF)
            {
                i++;
                continue;
            }
            byte marker = jpeg[i + 1];
            if (marker >= 0xC0 && marker <= 0xC2)
            {
                return (jpeg[i + 7] << 8) | jpeg[i + 8];
            }
            i += 2 + ((jpeg[i + 2] << 8) | jpeg[i + 3]);
        }
        return -1;
    }

    [Fact]
    public async Task PrivateEdition_IsHiddenFromOtherUsers()
    {
        using ServerFixture server = new ServerFixture();
        HttpClient admin = server.CreateClient();
        (await server.CompleteSetupAsync(admin)).EnsureSuccessStatusCode();
        UserRepository users = new UserRepository(server.ConnectionManager);
        long readerId = users.Add(new UserData { Username = "reader", PasswordHash = new PasswordHasher(PasswordHasher.DefaultIterations).Hash("reader-password"), Role = UserRole.User });
        string root = Path.Combine(server.LibraryRoot, "Import");
        SampleFiles.Epub(Path.Combine(root, "Frankenstein.epub"), new SampleFiles.Book { Title = "Frankenstein", Author = "Mary Shelley" });
        SampleFiles.Epub(Path.Combine(root, "The Time Machine.epub"), new SampleFiles.Book { Title = "The Time Machine", Author = "H. G. Wells" });
        LibraryData library = new LibraryData { Name = "Import", RootPath = root, Type = LibraryType.Books };
        new LibraryRepository(server.ConnectionManager).Add(library);
        ImportService import = NewImportService(server);
        import.ImportFile(new ImportRequest { Library = library, RelativePath = "Frankenstein.epub" });
        import.ImportFile(new ImportRequest { Library = library, RelativePath = "The Time Machine.epub", PrivateToUserId = readerId });
        await server.WaitForCoversAsync();

        HttpClient reader = server.CreateClient();
        (await reader.PostAsJsonAsync("/api/sessions/v1", new { username = "reader", password = "reader-password", installId = "r1" }, Cancel)).EnsureSuccessStatusCode();

        Assert.Equal(2, await CountBooks(reader, library.Id));
        Assert.Equal(1, await CountBooks(admin, library.Id));
    }

    private static async Task<int> CountBooks(HttpClient client, long libraryId)
    {
        string json = await client.GetStringAsync($"/api/books/v1?libraryId={libraryId}", Cancel);
        return JsonDocument.Parse(json).RootElement.GetProperty("books").GetArrayLength();
    }

    private static string Query(ServerFixture server, string sql)
    {
        using Microsoft.Data.Sqlite.SqliteConnection connection = server.ConnectionManager.CreateConnection();
        using Microsoft.Data.Sqlite.SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return System.Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }
}

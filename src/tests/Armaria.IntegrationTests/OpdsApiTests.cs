using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Xunit;

namespace Armaria.IntegrationTests;

// The OPDS catalog through the real host: signed in
// with an e-reader's device password, per user, paged, with KOReader kept away from AZW3.
public sealed class OpdsApiTests
{
    private const string KoReader = "KOReader/2026.07.1 (Kobo_storm; Linux; arm; https://github.com/koreader/koreader) LuaSocket/3.1.0";
    private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheCatalog_NeedsADevicePassword_AndAnswersHead()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        AddLibrary(server, "Books");
        HttpClient opds = await EReader(server);

        HttpResponseMessage none = await server.CreateClient(useCookies: false).GetAsync("/opds", Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, none.StatusCode);
        Assert.Equal("Basic", none.Headers.WwwAuthenticate.Single().Scheme);
        // The signed-in app's cookie doesn't open it.
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.Client.GetAsync("/opds", Cancel)).StatusCode);

        HttpResponseMessage head = await opds.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/opds"), Cancel);
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.StartsWith("application/atom+xml", head.Content.Headers.ContentType.MediaType);

        XElement root = await Feed(opds, "/opds");
        Assert.Equal(new[] { "Continue Reading", "Books" }, Titles(root));
        Assert.Contains(root.Elements(Atom + "link"), l => (string)l.Attribute("rel") == "search");
        Assert.Equal(HttpStatusCode.NotFound, (await opds.GetAsync("/opds/nothing", Cancel)).StatusCode);
    }

    [Fact]
    public async Task ABook_ListsEachFile_AndKOReaderNeverSeesAzw3()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = AddLibrary(server, "Books");
        ImportedIds dune = AddBook(server, library, "Dune.epub", "Dune", FileFormat.Epub, "A desert planet.");
        AddFile(server, library, dune, "Dune.azw3", FileFormat.Azw3);
        AddBook(server, library, "Kindle Only.azw3", "Kindle Only", FileFormat.Azw3);
        HttpClient opds = await EReader(server);

        XElement all = await Feed(opds, $"/opds/libraries/{library}/books");
        XElement entry = all.Elements(Atom + "entry").Single(e => (string)e.Element(Atom + "title") == "Dune");
        Assert.Equal("A desert planet.", (string)entry.Element(Atom + "summary"));
        Assert.Equal("Frank Herbert", (string)entry.Element(Atom + "author").Element(Atom + "name"));
        Assert.Equal(new[] { "Standard – EPUB", "Standard – AZW3" }, Acquisitions(entry).Select(l => (string)l.Attribute("title")));
        Assert.Equal("application/epub+zip", (string)Acquisitions(entry).First().Attribute("type"));
        Assert.Equal(2, Titles(all).Length);

        opds.DefaultRequestHeaders.UserAgent.ParseAdd(KoReader);
        XElement forKoReader = await Feed(opds, $"/opds/libraries/{library}/books");
        Assert.Equal(new[] { "Dune" }, Titles(forKoReader));
        Assert.Equal(new[] { "Standard – EPUB" }, Acquisitions(forKoReader.Element(Atom + "entry")).Select(l => (string)l.Attribute("title")));
    }

    [Fact]
    public async Task Downloads_AreTheFilesBytes_WithRanges()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = AddLibrary(server, "Books");
        byte[] bytes = Encoding.UTF8.GetBytes("pretend this is an EPUB");
        File.WriteAllBytes(Path.Combine(server.LibraryRoot, "Dune.epub"), bytes);
        AddBook(server, library, "Dune.epub", "Dune", FileFormat.Epub);
        HttpClient opds = await EReader(server);

        XElement feed = await Feed(opds, $"/opds/libraries/{library}/books");
        string href = (string)Acquisitions(feed.Element(Atom + "entry")).Single().Attribute("href");
        HttpResponseMessage whole = await opds.GetAsync(href, Cancel);
        HttpRequestMessage partial = new HttpRequestMessage(HttpMethod.Get, href);
        partial.Headers.Range = new RangeHeaderValue(0, 6);
        HttpResponseMessage range = await opds.SendAsync(partial, Cancel);

        Assert.Equal(bytes, await whole.Content.ReadAsByteArrayAsync(Cancel));
        Assert.Equal("Dune.epub", whole.Content.Headers.ContentDisposition.FileName.Trim('"'));
        Assert.Equal(HttpStatusCode.PartialContent, range.StatusCode);
        Assert.Equal("pretend", await range.Content.ReadAsStringAsync(Cancel));
        Assert.Equal(HttpStatusCode.NotFound, (await opds.GetAsync("/opds/books/999/files/999", Cancel)).StatusCode);
    }

    [Fact]
    public async Task Feeds_ArePagedByFifty()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = AddLibrary(server, "Books");
        for (int i = 0; i < 51; i++)
        {
            AddBook(server, library, $"Book {i:00}.epub", $"Book {i:00}", FileFormat.Epub);
        }
        HttpClient opds = await EReader(server);

        XElement first = await Feed(opds, $"/opds/libraries/{library}/books");
        string next = Link(first, "next");
        XElement second = await Feed(opds, next);

        Assert.Equal(50, Titles(first).Length);
        Assert.Null(Link(first, "previous"));
        Assert.Equal($"/opds/libraries/{library}/books?page=2", next);
        Assert.Equal(new[] { "Book 50" }, Titles(second));
        Assert.Null(Link(second, "next"));
        Assert.Equal($"/opds/libraries/{library}/books", Link(second, "previous"));
    }

    [Fact]
    public async Task AuthorsSeriesGenresAndSearch_LeadToTheirBooks()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = AddLibrary(server, "Books");
        AddBook(server, library, "Children of Dune.epub", "Children of Dune", FileFormat.Epub, series: ("Dune Chronicles", 3));
        AddBook(server, library, "Dune.epub", "Dune", FileFormat.Epub, series: ("Dune Chronicles", 1));
        AddBook(server, library, "Dune Messiah.epub", "Dune Messiah", FileFormat.Epub, series: ("Dune Chronicles", 2));
        HttpClient opds = await EReader(server);

        XElement nav = await Feed(opds, $"/opds/libraries/{library}");
        Assert.Equal(new[] { "Recently Added", "All Books", "Authors", "Series", "Genres" }, Titles(nav));

        XElement authors = await Feed(opds, $"/opds/libraries/{library}/authors");
        XElement author = Assert.Single(authors.Elements(Atom + "entry"));
        Assert.Equal(("Frank Herbert", "3 books"), ((string)author.Element(Atom + "title"), (string)author.Element(Atom + "content")));
        Assert.Equal(3, Titles(await Feed(opds, Subsection(author))).Length);

        XElement series = Assert.Single((await Feed(opds, $"/opds/libraries/{library}/series")).Elements(Atom + "entry"));
        XElement inOrder = await Feed(opds, Subsection(series));
        Assert.Equal(new[] { "Dune", "Dune Messiah", "Children of Dune" }, Titles(inOrder));
        Assert.StartsWith("Dune Chronicles #1", (string)inOrder.Element(Atom + "entry").Element(Atom + "summary"));

        XElement genre = Assert.Single((await Feed(opds, $"/opds/libraries/{library}/genres")).Elements(Atom + "entry"));
        Assert.Equal("Science Fiction", (string)genre.Element(Atom + "title"));
        Assert.Equal(3, Titles(await Feed(opds, Subsection(genre))).Length);

        XElement found = await Feed(opds, "/opds/search?q=messiah");
        Assert.Equal(new[] { "Dune Messiah" }, Titles(found));
        XElement byName = await Feed(opds, "/opds/search?q=herbert");
        Assert.Equal("Frank Herbert", (string)byName.Element(Atom + "entry").Element(Atom + "title"));
        Assert.Contains("opensearch", await opds.GetStringAsync("/opds/search.xml", Cancel));
    }

    [Fact]
    public async Task AnotherUsersPrivateEdition_IsntInTheirFeeds()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = AddLibrary(server, "Books");
        long adminId = new UserRepository(server.ConnectionManager).GetByUsername(ServerFixture.AdminUsername).Id;
        AddBook(server, library, "Shared.epub", "Shared", FileFormat.Epub);
        AddBook(server, library, "Admins Diary.epub", "Admins Diary", FileFormat.Epub, privateTo: adminId);
        HttpClient admin = await EReader(server);
        HttpClient reader = await EReader(server, "reader");

        Assert.Equal(2, Titles(await Feed(admin, $"/opds/libraries/{library}/books")).Length);
        Assert.Equal(new[] { "Shared" }, Titles(await Feed(reader, $"/opds/libraries/{library}/books")));
        Assert.Empty(Titles(await Feed(reader, "/opds/search?q=diary")));
    }

    // An OPDS client signed in with a fresh e-reader of the admin's, or of a new user's.
    private static async Task<HttpClient> EReader(ServerFixture server, string username = null)
    {
        HttpClient app = server.Client;
        if (username != null)
        {
            (await server.Client.PostAsJsonAsync("/api/users/v1", new { username, password = "reader-password", role = "user" }, Cancel)).EnsureSuccessStatusCode();
            app = server.CreateClient();
            (await app.PostAsJsonAsync("/api/sessions/v1",
                new { username, password = "reader-password", installId = username, deviceName = "Phone" }, Cancel)).EnsureSuccessStatusCode();
        }
        HttpResponseMessage added = await app.PostAsJsonAsync("/api/devices/v1/ereaders", new { name = "Kobo" }, Cancel);
        string password = JsonDocument.Parse(await added.Content.ReadAsStringAsync(Cancel)).RootElement.GetProperty("password").GetString();
        HttpClient opds = server.CreateClient(useCookies: false);
        opds.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username ?? ServerFixture.AdminUsername}:{password}")));
        return opds;
    }

    private static async Task<XElement> Feed(HttpClient opds, string url)
    {
        HttpResponseMessage response = await opds.GetAsync(url, Cancel);
        string body = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(response.IsSuccessStatusCode, $"{url}: {(int)response.StatusCode} {body}");
        return XDocument.Parse(body).Root;
    }

    private static string[] Titles(XElement feed)
    {
        return feed.Elements(Atom + "entry").Select(e => (string)e.Element(Atom + "title")).ToArray();
    }

    private static string Link(XElement feed, string rel)
    {
        return (string)feed.Elements(Atom + "link").FirstOrDefault(l => (string)l.Attribute("rel") == rel)?.Attribute("href");
    }

    private static string Subsection(XElement entry)
    {
        return (string)entry.Elements(Atom + "link").Single(l => (string)l.Attribute("rel") == "subsection").Attribute("href");
    }

    private static XElement[] Acquisitions(XElement entry)
    {
        return entry.Elements(Atom + "link").Where(l => (string)l.Attribute("rel") == "http://opds-spec.org/acquisition").ToArray();
    }

    private static long AddLibrary(ServerFixture server, string name)
    {
        return new LibraryRepository(server.ConnectionManager).Add(new LibraryData { Name = name, RootPath = server.LibraryRoot, Type = LibraryType.Books });
    }

    private static ImportedIds AddBook(ServerFixture server, long library, string path, string title, FileFormat format,
        string description = null, (string Name, double Position)? series = null, long? privateTo = null)
    {
        ImportData data = new ImportData
        {
            Format = format,
            StoredFile = new StoredFileData { LibraryId = library, RelativePath = path, Sha256 = path, KoreaderMd5 = "m", SizeBytes = 23, ModifiedAt = 1 },
            Book = new BookData { Title = title, SortTitle = title, Description = description },
            Edition = new EditionData { Name = "Standard", LookupState = LookupState.NoIsbn, PrivateToUserId = privateTo },
        };
        data.Contributors.Add(new ContributorData { Name = "Frank Herbert", SortName = "Herbert, Frank", Role = "aut" });
        data.Genres.Add("Science Fiction");
        if (series != null)
        {
            data.Series.Add(new SeriesEntryData { Name = series.Value.Name, SortName = series.Value.Name, Position = series.Value.Position });
        }
        return new ImportRepository(server.ConnectionManager).Import(data);
    }

    private static void AddFile(ServerFixture server, long library, ImportedIds ids, string path, FileFormat format)
    {
        new ImportRepository(server.ConnectionManager).Import(new ImportData
        {
            Format = format,
            ExistingBookId = ids.BookId,
            ExistingEditionId = ids.EditionId,
            StoredFile = new StoredFileData { LibraryId = library, RelativePath = path, Sha256 = path, KoreaderMd5 = "m", SizeBytes = 30, ModifiedAt = 1 },
        });
    }
}

using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Xunit;

namespace Armaria.IntegrationTests;

// The browse API through the real host: JSON shapes (GaldrJson needs every response type
// registered), routing, and a download of a real file.
public sealed class BrowseApiTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ListGroupsDiscoverAuthorAndSeries_ReturnTheirShapes()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = new LibraryRepository(server.ConnectionManager).Add(new LibraryData { Name = "Books", RootPath = server.LibraryRoot, Type = LibraryType.Books });
        ImportedIds first = AddBook(server, library, "Final Empire.epub", "The Final Empire", 1);
        AddBook(server, library, "Well of Ascension.epub", "The Well of Ascension", 2);

        JsonElement firstPage = await GetJson(server.Client, $"/api/books/v1?libraryId={library}&group=series&sort=series&limit=1");
        JsonElement page = await GetJson(server.Client, $"/api/books/v1?libraryId={library}&group=series&sort=series&limit=1&offset=1");
        JsonElement groups = await GetJson(server.Client, $"/api/books/v1/groups?libraryId={library}&group=series");
        JsonElement discover = await GetJson(server.Client, "/api/books/v1/discover");
        JsonElement details = await GetJson(server.Client, $"/api/books/v1/{first.BookId}");
        long authorId = details.GetProperty("contributors")[0].GetProperty("id").GetInt64();
        long seriesId = details.GetProperty("series")[0].GetProperty("id").GetInt64();
        JsonElement author = await GetJson(server.Client, $"/api/authors/v1/{authorId}");
        JsonElement series = await GetJson(server.Client, $"/api/series/v1/{seriesId}");
        JsonElement libraries = await GetJson(server.Client, "/api/libraries/v1");
        JsonElement facets = await GetJson(server.Client, $"/api/libraries/v1/{library}/facets");

        Assert.Equal(2, firstPage.GetProperty("total").GetInt32());
        Assert.Equal(JsonValueKind.Null, page.GetProperty("total").ValueKind);
        JsonElement book = page.GetProperty("books")[0];
        Assert.Equal("The Well of Ascension", book.GetProperty("title").GetString());
        Assert.Equal("mistborn", book.GetProperty("groupKey").GetString());
        Assert.Equal(2, book.GetProperty("series")[0].GetProperty("position").GetDouble());
        Assert.Equal("Mistborn", groups.GetProperty("groups")[0].GetProperty("name").GetString());
        Assert.Equal(2, groups.GetProperty("groups")[0].GetProperty("count").GetInt32());
        Assert.Equal(2, discover.GetProperty("total").GetInt32());
        Assert.Equal("Brandon Sanderson", author.GetProperty("name").GetString());
        Assert.Equal(2, author.GetProperty("bookCount").GetInt32());
        Assert.Equal("Brandon Sanderson", series.GetProperty("authors")[0].GetProperty("name").GetString());
        Assert.Equal(2, libraries.GetProperty("libraries")[0].GetProperty("bookCount").GetInt32());
        Assert.Equal("Fantasy", facets.GetProperty("genres")[0].GetProperty("name").GetString());
        Assert.Equal(2, facets.GetProperty("genres")[0].GetProperty("count").GetInt32());
        Assert.Equal("epic", facets.GetProperty("tags")[0].GetProperty("name").GetString());
        JsonElement file = details.GetProperty("editions")[0].GetProperty("files")[0];
        Assert.Equal("epub", file.GetProperty("format").GetString());
    }

    [Fact]
    public async Task BookDetails_EditionCoverComesWithItsSize()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = new LibraryRepository(server.ConnectionManager).Add(new LibraryData { Name = "Books", RootPath = server.LibraryRoot, Type = LibraryType.Books });
        ImportedIds ids = AddBook(server, library, "Dune.epub", "Dune", 1);
        string publicId = new string('c', 32);
        Query(server, $"INSERT INTO cover (public_id, source, width, height, processed_at, created_at) VALUES ('{publicId}', 'embedded', 400, 640, 1, 1)");
        Query(server, $"UPDATE edition SET cover_id = (SELECT id FROM cover WHERE public_id = '{publicId}') WHERE id = {ids.EditionId}");

        JsonElement edition = (await GetJson(server.Client, $"/api/books/v1/{ids.BookId}")).GetProperty("editions")[0];

        Assert.Equal($"/covers/{publicId}-600.jpg", edition.GetProperty("coverUrl").GetString());
        Assert.Equal(400, edition.GetProperty("coverWidth").GetInt32());
        Assert.Equal(640, edition.GetProperty("coverHeight").GetInt32());
    }

    [Fact]
    public async Task Search_FindsBooksAuthorsAndSeries_AndRejectsBadQueries()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = new LibraryRepository(server.ConnectionManager).Add(new LibraryData { Name = "Books", RootPath = server.LibraryRoot, Type = LibraryType.Books });
        AddBook(server, library, "Final Empire.epub", "The Final Empire", 1);
        AddBook(server, library, "Well of Ascension.epub", "The Well of Ascension", 2);

        JsonElement byTitle = await GetJson(server.Client, "/api/search/v1?q=WELL%20OF%20ASC");
        JsonElement byAuthor = await GetJson(server.Client, "/api/search/v1?q=sanderson");
        JsonElement seriesOnly = await GetJson(server.Client, "/api/search/v1?q=mistb&kinds=series");
        JsonElement sliced = await GetJson(server.Client, "/api/search/v1?q=the&kinds=books&offset=1&limit=1");
        JsonElement none = await GetJson(server.Client, "/api/search/v1?q=");
        HttpResponseMessage tooLong = await server.Client.GetAsync($"/api/search/v1?q={new string('x', 201)}", Cancel);
        HttpResponseMessage badKind = await server.Client.GetAsync("/api/search/v1?q=x&kinds=magazines", Cancel);
        HttpResponseMessage signedOut = await server.CreateClient(useCookies: false).GetAsync("/api/search/v1?q=final", Cancel);

        JsonElement book = Assert.Single(byTitle.GetProperty("results").EnumerateArray());
        Assert.Equal("book", book.GetProperty("kind").GetString());
        Assert.Equal("The Well of Ascension", book.GetProperty("name").GetString());
        Assert.Equal(4, book.GetProperty("matchStart").GetInt32());
        Assert.Equal(11, book.GetProperty("matchLength").GetInt32());
        Assert.Equal("Brandon Sanderson", book.GetProperty("authors")[0].GetString());
        JsonElement author = Assert.Single(byAuthor.GetProperty("results").EnumerateArray());
        Assert.Equal(("author", 2), (author.GetProperty("kind").GetString(), author.GetProperty("bookCount").GetInt32()));
        JsonElement series = Assert.Single(seriesOnly.GetProperty("results").EnumerateArray());
        Assert.Equal(("Mistborn", 2), (series.GetProperty("name").GetString(), series.GetProperty("bookCount").GetInt32()));
        Assert.Equal("Brandon Sanderson", series.GetProperty("authors")[0].GetString());
        Assert.Equal(2, sliced.GetProperty("total").GetInt32());
        Assert.Equal("The Well of Ascension", Assert.Single(sliced.GetProperty("results").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal(0, none.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badKind.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, signedOut.StatusCode);
    }

    [Fact]
    public async Task ListBooks_InvalidSortAndUnknownLibrary()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();

        HttpResponseMessage badSort = await server.Client.GetAsync("/api/books/v1?sort=rating", Cancel);
        HttpResponseMessage noLibrary = await server.Client.GetAsync("/api/books/v1?libraryId=42", Cancel);

        Assert.Equal(HttpStatusCode.BadRequest, badSort.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, noLibrary.StatusCode);
    }

    [Fact]
    public async Task DownloadFile_SendsTheBytesWithItsName_AndNeedsASession()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = new LibraryRepository(server.ConnectionManager).Add(new LibraryData { Name = "Books", RootPath = server.LibraryRoot, Type = LibraryType.Books });
        Directory.CreateDirectory(Path.Combine(server.LibraryRoot, "Sanderson"));
        File.WriteAllText(Path.Combine(server.LibraryRoot, "Sanderson", "Final Empire.epub"), "epub bytes");
        ImportedIds ids = AddBook(server, library, "Sanderson/Final Empire.epub", "The Final Empire", 1);
        long fileId = long.Parse(Query(server, $"SELECT id FROM file WHERE edition_id = {ids.EditionId}"));
        string url = $"/api/books/v1/{ids.BookId}/files/{fileId}/download";

        HttpResponseMessage response = await server.Client.GetAsync(url, Cancel);
        HttpResponseMessage signedOut = await server.CreateClient(useCookies: false).GetAsync(url, Cancel);
        HttpResponseMessage wrongBook = await server.Client.GetAsync($"/api/books/v1/{ids.BookId + 1}/files/{fileId}/download", Cancel);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("epub bytes", await response.Content.ReadAsStringAsync(Cancel));
        Assert.Equal("application/epub+zip", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Final Empire.epub", response.Content.Headers.ContentDisposition?.FileNameStar ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Equal(HttpStatusCode.Unauthorized, signedOut.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, wrongBook.StatusCode);
    }

    // The reader opening a book again: the browser revalidates with the ETag (the stored
    // file's SHA-256) and gets a 304 with no body.
    [Fact]
    public async Task DownloadFile_RevalidatesByItsHash()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        long library = new LibraryRepository(server.ConnectionManager).Add(new LibraryData { Name = "Books", RootPath = server.LibraryRoot, Type = LibraryType.Books });
        File.WriteAllText(Path.Combine(server.LibraryRoot, "Elantris.epub"), "epub bytes");
        ImportedIds ids = AddBook(server, library, "Elantris.epub", "Elantris", 1);
        long fileId = long.Parse(Query(server, $"SELECT id FROM file WHERE edition_id = {ids.EditionId}"));
        string url = $"/api/books/v1/{ids.BookId}/files/{fileId}/download";

        HttpResponseMessage first = await server.Client.GetAsync(url, Cancel);
        Assert.Equal("\"Elantris.epub\"", first.Headers.ETag?.Tag);
        Assert.True(first.Headers.CacheControl.Private);
        Assert.True(first.Headers.CacheControl.NoCache);

        using HttpRequestMessage again = new HttpRequestMessage(HttpMethod.Get, url);
        again.Headers.IfNoneMatch.Add(first.Headers.ETag);
        HttpResponseMessage unchanged = await server.Client.SendAsync(again, Cancel);
        Assert.Equal(HttpStatusCode.NotModified, unchanged.StatusCode);
        Assert.Empty(await unchanged.Content.ReadAsByteArrayAsync(Cancel));

        // The file was rescanned with new bytes: a new hash, so the whole file again.
        Query(server, $"UPDATE stored_file SET sha256 = 'changed' WHERE relative_path = 'Elantris.epub'");
        using HttpRequestMessage changed = new HttpRequestMessage(HttpMethod.Get, url);
        changed.Headers.IfNoneMatch.Add(first.Headers.ETag);
        HttpResponseMessage fresh = await server.Client.SendAsync(changed, Cancel);
        Assert.Equal(HttpStatusCode.OK, fresh.StatusCode);
        Assert.Equal("epub bytes", await fresh.Content.ReadAsStringAsync(Cancel));
    }

    private static ImportedIds AddBook(ServerFixture server, long library, string path, string title, double position)
    {
        ImportData data = new ImportData
        {
            Format = FileFormat.Epub,
            StoredFile = new StoredFileData { LibraryId = library, RelativePath = path, Sha256 = path, KoreaderMd5 = "m", SizeBytes = 10, ModifiedAt = 1 },
            Book = new BookData { Title = title, SortTitle = title },
            Edition = new EditionData { Name = "Standard", LookupState = LookupState.NoIsbn },
        };
        data.Contributors.Add(new ContributorData { Name = "Brandon Sanderson", SortName = "Sanderson, Brandon", Role = "aut" });
        data.Series.Add(new SeriesEntryData { Name = "Mistborn", SortName = "Mistborn", Position = position });
        data.Genres.Add("Fantasy");
        data.Tags.Add("epic");
        return new ImportRepository(server.ConnectionManager).Import(data);
    }

    private static string Query(ServerFixture server, string sql)
    {
        using Microsoft.Data.Sqlite.SqliteConnection connection = server.ConnectionManager.CreateConnection();
        using Microsoft.Data.Sqlite.SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return System.Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<JsonElement> GetJson(HttpClient client, string url)
    {
        HttpResponseMessage response = await client.GetAsync(url, Cancel);
        string body = await response.Content.ReadAsStringAsync(Cancel);
        Assert.True(response.IsSuccessStatusCode, $"{url}: {(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }
}

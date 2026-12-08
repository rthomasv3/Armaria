using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Scanning;
using Armaria.Server.Scanning.Models;
using Xunit;

namespace Armaria.IntegrationTests.Scanning;

// Books laid out by the naming convention in a temporary library, scanned by the server's
// own scanner (real files, database, covers and log).
public sealed class ConventionScanTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ConventionLibrary_ScansIntoBooks_ThenMovesAndRescans()
    {
        using ServerFixture server = new ServerFixture();
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string root = Path.Combine(server.LibraryRoot, "Books");
        string pride = Path.Combine(root, "Jane Austen", "Pride and Prejudice");
        SampleFiles.Book prideBook = new SampleFiles.Book { Title = "Pride and Prejudice", Author = "Jane Austen" };
        SampleFiles.Epub(Path.Combine(pride, "Pride and Prejudice.epub"), prideBook);
        SampleFiles.Mobi(Path.Combine(pride, "Pride and Prejudice.azw3"), prideBook, kf8: true);
        SampleFiles.Mobi(Path.Combine(pride, "Pride and Prejudice - Old Kindle.mobi"), prideBook, kf8: false);
        SampleFiles.Epub(Path.Combine(root, "H. G. Wells", "The Time Machine", "The Time Machine.epub"),
            new SampleFiles.Book { Title = "The Time Machine", Author = "H. G. Wells" });
        SampleFiles.Pdf(Path.Combine(root, "Field Notes", "Field Notes.pdf"), "Field Notes", "Ada Lovelace");
        SampleFiles.LockedPdf(Path.Combine(root, "Field Notes", "Field Notes - Locked.pdf"), "Field Notes");
        SampleFiles.Comic(Path.Combine(root, "Harbor Lights", "Harbor Lights v01.cbz"));
        LibraryData library = new LibraryData { Name = "Books", RootPath = root, Type = LibraryType.Books };
        new LibraryRepository(server.ConnectionManager).Add(library);
        ILibraryScanner scanner = server.Services.GetRequiredService<ILibraryScanner>();

        ScanSummary first = scanner.Scan(library, System.Threading.CancellationToken.None);

        Assert.Equal(WalkStatus.Complete, first.Status);
        Assert.Equal(5, first.Added);
        Assert.Equal(2, first.Problems);
        JsonElement books = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1?libraryId={library.Id}", Cancel))
            .RootElement.GetProperty("books");
        Assert.Equal(new[] { "Field Notes", "Pride and Prejudice", "The Time Machine" },
            books.EnumerateArray().Select(b => b.GetProperty("title").GetString()).OrderBy(t => t));
        Assert.Equal("Old Kindle,Standard", Query(server, "SELECT group_concat(name) FROM (SELECT e.name FROM edition e JOIN book b ON b.id = e.book_id WHERE b.title = 'Pride and Prejudice' ORDER BY e.name)"));
        Assert.Equal("2", Query(server, "SELECT COUNT(*) FROM file f JOIN edition e ON e.id = f.edition_id WHERE e.name = 'Standard' AND e.book_id = (SELECT id FROM book WHERE title = 'Pride and Prejudice')"));

        ScanSummary second = scanner.Scan(library, System.Threading.CancellationToken.None);
        Assert.Equal(0, second.Added + second.Changed + second.Moved + second.Regrouped + second.NowMissing + second.Problems);

        string bookId = Query(server, "SELECT id FROM book WHERE title = 'The Time Machine'");
        Directory.Move(Path.Combine(root, "H. G. Wells"), Path.Combine(root, "Wells"));
        ScanSummary third = scanner.Scan(library, System.Threading.CancellationToken.None);
        Assert.Equal(1, third.Moved);
        Assert.Equal(bookId, Query(server, "SELECT id FROM book WHERE title = 'The Time Machine'"));

        // A book whose only file is gone disappears from the list, but stays (as missing) for 7 days.
        File.Delete(Path.Combine(root, "Wells", "The Time Machine", "The Time Machine.epub"));
        Assert.Equal(1, scanner.Scan(library, System.Threading.CancellationToken.None).NowMissing);
        JsonElement visible = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1?libraryId={library.Id}", Cancel))
            .RootElement.GetProperty("books");
        Assert.DoesNotContain("The Time Machine", visible.EnumerateArray().Select(b => b.GetProperty("title").GetString()));
        JsonElement all = JsonDocument.Parse(await server.Client.GetStringAsync($"/api/books/v1?libraryId={library.Id}&includeMissing=true", Cancel))
            .RootElement.GetProperty("books");
        Assert.True(all.EnumerateArray().Single(b => b.GetProperty("title").GetString() == "The Time Machine").GetProperty("missing").GetBoolean());

        string log = await server.Client.GetStringAsync($"/api/logs/v1/armaria-{DateTime.Now:yyyy-MM-dd}.log", Cancel);
        Assert.Contains("Can't import \"Field Notes/Field Notes - Locked.pdf\" in library \"Books\": Password-protected", log);
        Assert.Contains("Can't import \"Harbor Lights/Harbor Lights v01.cbz\" in library \"Books\": Comic archives belong in a Comics library.", log);
        Assert.Contains("Scanned \"Books\" in ", log);
    }

    private static string Query(ServerFixture server, string sql)
    {
        using SqliteConnection connection = server.ConnectionManager.CreateConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }
}

using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Armaria.Server.Metadata.Models;
using Xunit;

namespace Armaria.IntegrationTests.Metadata;

// The whole path in a real server: a scan imports a book with an ISBN, the lookup worker
// wakes after the scan and fills only the gaps (here through the fake source).
public sealed class LookupScanTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ScannedBook_IsLookedUp_AndOnlyItsGapsAreFilled()
    {
        using ServerFixture server = new ServerFixture();
        MetadataMatch match = new MetadataMatch { EditionKey = "/books/OL1M", Description = "From the source.", PageCount = 483 };
        match.Subjects.Add("Pirates");
        server.Metadata.MatchAnything = match;
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();
        string root = Path.Combine(server.LibraryRoot, "Books");
        SampleFiles.Epub(Path.Combine(root, "H. G. Wells", "The Time Machine", "The Time Machine.epub"),
            new SampleFiles.Book { Title = "The Time Machine", Author = "H. G. Wells", Isbn = "9780000000019" });

        HttpResponseMessage created = await server.Client.PostAsJsonAsync("/api/libraries/v1",
            new { name = "Books", rootPath = root, type = "books" }, Cancel);
        created.EnsureSuccessStatusCode();

        string state = await WaitForLookupAsync(server);
        Assert.Equal("matched", state);
        Assert.Single(server.Metadata.RequestedIsbns);
        Assert.Equal("483", Query(server, "SELECT page_count FROM edition"));
        // The EPUB has no description of its own, so that's a gap too; the title never changes.
        Assert.Equal("From the source.", Query(server, "SELECT description FROM book"));
        Assert.Equal("The Time Machine", Query(server, "SELECT title FROM book"));
    }

    private static async Task<string> WaitForLookupAsync(ServerFixture server)
    {
        string state = null;
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        while ((state == null || state == "" || state == "pending") && DateTime.UtcNow < deadline)
        {
            state = Query(server, "SELECT lookup_state FROM edition");
            if (state == "" || state == "pending")
            {
                await Task.Delay(50, Cancel);
            }
        }
        return state;
    }

    private static string Query(ServerFixture server, string sql)
    {
        using SqliteConnection connection = server.ConnectionManager.CreateConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }
}

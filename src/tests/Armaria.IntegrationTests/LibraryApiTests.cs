using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Xunit;

namespace Armaria.IntegrationTests;

public sealed class LibraryApiTests
{
    [Fact]
    public async Task ListLibraries_ReturnsCamelCaseJson()
    {
        using ServerFixture server = new ServerFixture();
        LibraryRepository repository = new LibraryRepository(server.ConnectionManager);
        repository.Add(new LibraryData { Name = "Manga", RootPath = "/library/manga", Type = LibraryType.Comics });
        (await server.CompleteSetupAsync(server.Client)).EnsureSuccessStatusCode();

        HttpResponseMessage response = await server.Client.GetAsync("/api/libraries/v1", TestContext.Current.CancellationToken);
        string json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("\"libraries\":[{\"id\":1,\"name\":\"Manga\",\"type\":\"comics\",\"bookCount\":0,\"coverUrls\":[]}]", json.Replace(" ", "").Replace("\n", "").Replace("\r", ""));
        Assert.DoesNotContain("rootPath", json);
    }

    [Fact]
    public void Database_UsesWalJournal()
    {
        using ServerFixture server = new ServerFixture();
        using SqliteConnection connection = server.ConnectionManager.CreateConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode";

        Assert.Equal("wal", (string)command.ExecuteScalar());
    }
}

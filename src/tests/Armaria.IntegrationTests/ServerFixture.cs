using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Armaria.Server;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Migrations;
using Armaria.Server.Endpoints.V1;
using Armaria.Server.Live;
using Armaria.Server.Logging;
using Armaria.Server.Metadata.Abstractions;
using Armaria.Server.Storage;
using Armaria.Server.Updates.Abstractions;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.IntegrationTests;

// Boots the real server pipeline (Kestrel, GaldrJson, endpoints, DI) on a random port,
// over a real database file in a temporary directory.
public sealed class ServerFixture : IDisposable
{
    public const string SetupCode = "TEST-CODE";
    public const string AdminUsername = "admin";
    public const string AdminPassword = "integration-test-password";

    private readonly WebApplication _app;
    private readonly LogService _log;

    // A temporary root holding the data folder and, beside it, folders for test libraries.
    public string TempRoot { get; }
    public string DataDirectory { get; }
    public string LibraryRoot { get; }
    public string LogsDirectory => Path.Combine(DataDirectory, "logs");
    public string WebRoot { get; }
    public ConnectionManager ConnectionManager { get; }
    public HttpClient Client { get; }
    // The server's own services, for driving pieces the API doesn't expose yet.
    public IServiceProvider Services => _app.Services;

    // What metadata lookups get back: nothing is found unless a test adds matches.
    public FakeMetadataSource Metadata { get; } = new FakeMetadataSource();

    // What the update check gets back: no release is out unless a test publishes one.
    public FakeReleaseSource Releases { get; } = new FakeReleaseSource();

    public ServerFixture()
    {
        TempRoot = Path.Combine(Path.GetTempPath(), $"armaria-it-{Guid.NewGuid():N}");
        DataDirectory = Path.Combine(TempRoot, "data");
        LibraryRoot = Path.Combine(TempRoot, "libraries");
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(LibraryRoot);
        ServerConfig config = new ServerConfig { DataDirectory = DataDirectory, SetupCode = SetupCode };

        // A stand-in for the built Vue app, so web app hosting is tested too.
        WebRoot = Path.Combine(DataDirectory, "wwwroot");
        Directory.CreateDirectory(WebRoot);
        File.WriteAllText(Path.Combine(WebRoot, "index.html"), "<!doctype html><title>Armaria test app</title>");

        ConnectionManager = new ConnectionManager();
        ConnectionManager.Open(config.DatabasePath, MigrationSet.All());

        // The real log, writing data/logs files; the console copy is dropped to keep test
        // output readable.
        _log = new LogService(config, new FileSystem(), TimeProvider.System, TextWriter.Null);
        // Metadata lookups never reach Open Library from tests, nor the update check GitHub.
        _app = ServerApp.Create(config, ConnectionManager, _log, new[] { "--webroot", WebRoot },
            services =>
            {
                services.AddSingleton<IMetadataSource>(Metadata);
                services.AddSingleton<IReleaseSource>(Releases);
            });
        _app.Urls.Add("http://127.0.0.1:0");
        _app.StartAsync().GetAwaiter().GetResult();

        Client = CreateClient();
    }

    // A separate client with its own cookie jar - a second browser.
    public HttpClient CreateClient(bool useCookies = true)
    {
        HttpClientHandler handler = new HttpClientHandler { UseCookies = useCookies };
        return new HttpClient(handler) { BaseAddress = new Uri(_app.Urls.First()) };
    }

    // Runs first-time setup through the API; the client keeps the admin's session cookie.
    public Task<HttpResponseMessage> CompleteSetupAsync(HttpClient client, string installId = "test-install")
    {
        return client.PostAsJsonAsync("/api/setup/v1", new
        {
            setupCode = SetupCode,
            username = AdminUsername,
            password = AdminPassword,
            installId,
            deviceName = "Test client",
        });
    }

    public Task<HttpResponseMessage> SignInAsync(HttpClient client, string password = AdminPassword, string installId = "test-install")
    {
        return client.PostAsJsonAsync("/api/sessions/v1", new
        {
            username = AdminUsername,
            password,
            installId,
            deviceName = "Test client",
        });
    }

    // Opens a live-updates socket signed in by these cookies, and returns once the server has
    // it on the hub's list. The server answers the connect a moment before that, and a hint
    // sent or a session ended in between wouldn't reach the socket. It counts up from the
    // connections there before, so no other socket may be closing while this one opens.
    public async Task<ClientWebSocket> ConnectLiveAsync(CookieContainer cookies, CancellationToken cancel)
    {
        LiveHub hub = Services.GetRequiredService<LiveHub>();
        int before = hub.Count;
        ClientWebSocket socket = new ClientWebSocket();
        socket.Options.Cookies = cookies;
        await socket.ConnectAsync(new Uri(_app.Urls.First().Replace("http://", "ws://") + LiveEndpoints.Path), cancel);

        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        while (hub.Count <= before && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5, cancel);
        }
        if (hub.Count <= before)
        {
            socket.Dispose();
            throw new TimeoutException("The server never listed the live-updates socket.");
        }
        return socket;
    }

    // Waits (up to 30 s) until the background cover worker has made every cover's sizes.
    public async Task WaitForCoversAsync()
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        long waiting = 1;
        while (waiting > 0 && DateTime.UtcNow < deadline)
        {
            using (Microsoft.Data.Sqlite.SqliteConnection connection = ConnectionManager.CreateConnection())
            using (Microsoft.Data.Sqlite.SqliteCommand count = connection.CreateCommand())
            {
                count.CommandText = "SELECT COUNT(*) FROM cover WHERE processed_at IS NULL";
                waiting = (long)count.ExecuteScalar();
            }
            if (waiting > 0)
            {
                await Task.Delay(20);
            }
        }
        if (waiting > 0)
        {
            throw new TimeoutException($"{waiting} covers still waiting for their sizes.");
        }
    }

    public void Dispose()
    {
        Client.Dispose();
        _app.StopAsync().GetAwaiter().GetResult();
        ConnectionManager.Close();
        _log.Dispose();
        WriteServerLogToTestOutput();
        Directory.Delete(TempRoot, recursive: true);
    }

    // The server's log goes into the test's output before its folder is deleted, so the
    // run's record (the TRX file in TestResults/, and the console for a failed test) shows
    // what the server was doing.
    private void WriteServerLogToTestOutput()
    {
        ITestOutputHelper output = TestContext.Current.TestOutputHelper;
        if (output != null && Directory.Exists(LogsDirectory))
        {
            foreach (string file in Directory.GetFiles(LogsDirectory).OrderBy(f => f, StringComparer.Ordinal))
            {
                output.WriteLine($"--- Server log: {Path.GetFileName(file)} ---");
                output.WriteLine(File.ReadAllText(file));
            }
        }
    }
}

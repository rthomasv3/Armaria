using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Armaria.Server;
using Armaria.Server.Logging;
using Armaria.Server.Updates;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Updates;

public sealed class UpdateCheckerTests
{
    private readonly FakeReleaseSource _source = new FakeReleaseSource();
    private readonly FakeLogService _log = new FakeLogService();
    private readonly FakeTimeProvider _time = new FakeTimeProvider();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ANewerRelease_IsAvailable_AndLoggedOnce()
    {
        _source.Publish("1.1.0");
        UpdateChecker checker = Create("1.0.0");
        Assert.Null(checker.Available);

        TimeSpan next = await checker.CheckOnce(Cancel);
        await checker.CheckOnce(Cancel);

        Assert.Equal(TimeSpan.FromHours(24), next);
        Assert.Equal("1.1.0", checker.Available.Version);
        Assert.Equal("https://github.com/rthomasv3/Armaria/releases/tag/v1.1.0", checker.Available.Url);
        Assert.Equal(new[] { "Armaria 1.1.0 is available (this server is 1.0.0): https://github.com/rthomasv3/Armaria/releases/tag/v1.1.0" },
            InfoLines());
    }

    [Fact]
    public async Task ALaterRelease_IsLoggedAgain()
    {
        _source.Publish("1.1.0");
        UpdateChecker checker = Create("1.0.0");
        await checker.CheckOnce(Cancel);

        _source.Publish("1.2.0");
        await checker.CheckOnce(Cancel);

        Assert.Equal("1.2.0", checker.Available.Version);
        Assert.Equal(2, InfoLines().Length);
    }

    [Theory]
    // A release candidate is told about the release that follows it.
    [InlineData("1.0.0-rc.2", "1.0.0", true)]
    [InlineData("1.0.0-rc.2+c8c425d", "1.0.0", true)]
    [InlineData("1.0.0", "1.0.1", true)]
    [InlineData("1.0.0", "1.0.0", false)]
    // A build of the release itself.
    [InlineData("1.0.0+c8c425d", "1.0.0", false)]
    // Ahead of the newest release.
    [InlineData("1.1.0-rc.1", "1.0.0", false)]
    [InlineData("2.0.0", "1.9.0", false)]
    // A build whose version can't be read is never told anything.
    [InlineData("unknown", "1.0.0", false)]
    public async Task OnlyAReleaseNewerThanThisServer_Counts(string running, string latest, bool available)
    {
        _source.Publish(latest);
        UpdateChecker checker = Create(running);

        await checker.CheckOnce(Cancel);

        Assert.Equal(available, checker.Available != null);
        Assert.Equal(available ? 1 : 0, InfoLines().Length);
    }

    [Fact]
    public async Task NoReleaseYet_IsNothing()
    {
        UpdateChecker checker = Create("1.0.0-rc.2");

        TimeSpan next = await checker.CheckOnce(Cancel);

        Assert.Equal(TimeSpan.FromHours(24), next);
        Assert.Null(checker.Available);
        Assert.Empty(InfoLines());
    }

    [Fact]
    public async Task ACheckWithoutAnAnswer_KeepsTheLastOne_AndComesBackInAnHour()
    {
        _source.Publish("1.1.0");
        UpdateChecker checker = Create("1.0.0");
        await checker.CheckOnce(Cancel);

        _source.Fail("Network is unreachable");
        TimeSpan next = await checker.CheckOnce(Cancel);

        Assert.Equal(TimeSpan.FromHours(1), next);
        Assert.Equal("1.1.0", checker.Available.Version);
        // Quiet: nothing an admin sees, only a debug line.
        Assert.Single(InfoLines());
        Assert.DoesNotContain(_log.Entries, e => e.Severity >= LogSeverity.Warn);
        Assert.Contains(_log.Entries, e => e.Severity == LogSeverity.Debug && e.Message.Contains("Network is unreachable"));
    }

    [Fact]
    public async Task AReleaseThatIsNoLongerNewer_ClearsIt()
    {
        _source.Publish("1.1.0");
        UpdateChecker checker = Create("1.0.0");
        await checker.CheckOnce(Cancel);

        // The release was taken down again.
        _source.Publish("1.0.0");
        await checker.CheckOnce(Cancel);

        Assert.Null(checker.Available);
    }

    [Fact]
    public async Task TurnedOff_NeverAsks()
    {
        _source.Publish("1.1.0");
        UpdateChecker checker = Create("1.0.0", on: false);

        await checker.StartAsync(Cancel);
        await checker.ExecuteTask;
        await checker.StopAsync(Cancel);

        Assert.Equal(0, _source.Calls);
        Assert.Null(checker.Available);
        Assert.Equal(new[] { "Update check: off (ARMARIA_UPDATE_CHECK)" }, InfoLines());
    }

    [Fact]
    public async Task TurnedOn_AsksAtStartup()
    {
        _source.Publish("1.1.0");
        UpdateChecker checker = Create("1.0.0");

        await checker.StartAsync(Cancel);
        for (int attempt = 0; attempt < 200 && checker.Available == null; attempt++)
        {
            await Task.Delay(10, Cancel);
        }
        await checker.StopAsync(Cancel);

        Assert.Equal(1, _source.Calls);
        Assert.Equal("1.1.0", checker.Available.Version);
        Assert.Equal("Update check: GitHub Releases, now and once a day (ARMARIA_UPDATE_CHECK=off turns it off)", InfoLines()[0]);
    }

    private UpdateChecker Create(string running, bool on = true)
    {
        return new UpdateChecker(_source, new ServerConfig { UpdateCheck = on }, _log, _time, running);
    }

    private string[] InfoLines()
    {
        return _log.Entries.Where(e => e.Severity == LogSeverity.Info).Select(e => e.Message).ToArray();
    }
}

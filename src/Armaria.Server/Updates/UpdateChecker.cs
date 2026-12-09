using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Updates.Abstractions;
using Armaria.Server.Updates.Models;

namespace Armaria.Server.Updates;

// Asks whether a newer full release of Armaria is out: once when the server starts, then
// once a day, and an hour after a check that got no answer. What it finds is kept in memory
// for Settings -> About (admins) and logged once per release. A server on a pre-release is
// told about the full release that follows it; nobody is told about a pre-release.
// ARMARIA_UPDATE_CHECK=off turns it off: the release source is then never asked.
public sealed class UpdateChecker : BackgroundService, IUpdateStatus
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(24);
    public static readonly TimeSpan RetryInterval = TimeSpan.FromHours(1);

    private readonly IReleaseSource _source;
    private readonly ServerConfig _config;
    private readonly ILogService _log;
    private readonly TimeProvider _time;
    private readonly string _running;
    // Null when this build's version can't be read: nothing is ever reported as newer.
    private readonly ReleaseVersion _runningVersion;
    private volatile AvailableRelease _available;
    private string _logged;

    // running is this server's version as About shows it ("1.2.0", "1.2.0-rc.1+c8c425d").
    public UpdateChecker(IReleaseSource source, ServerConfig config, ILogService log, TimeProvider time, string running)
    {
        _source = source;
        _config = config;
        _log = log;
        _time = time;
        _running = running;
        _runningVersion = ReleaseVersion.Parse(running);
    }

    public AvailableRelease Available => _available;

    // One check; returns how long to wait before the next. A check without an answer keeps
    // what the last one found. The background loop calls this; tests call it directly.
    public async Task<TimeSpan> CheckOnce(CancellationToken stopping)
    {
        TimeSpan next = Interval;
        ReleaseLookup lookup = await _source.GetLatest(stopping).ConfigureAwait(false);
        if (lookup.Status == ReleaseLookupStatus.Failed)
        {
            next = RetryInterval;
            _log.Debug($"The update check got no answer ({lookup.Problem}); trying again in an hour");
        }
        else
        {
            AvailableRelease available = null;
            if (lookup.Status == ReleaseLookupStatus.Found && _runningVersion != null && lookup.Version.CompareTo(_runningVersion) > 0)
            {
                available = new AvailableRelease { Version = lookup.Version.ToString(), Url = lookup.Url };
                if (_logged != available.Version)
                {
                    _logged = available.Version;
                    _log.Info($"Armaria {available.Version} is available (this server is {_running}): {available.Url}");
                }
            }
            else
            {
                _log.Debug(lookup.Status == ReleaseLookupStatus.Found
                    ? $"Update check: the newest release is {lookup.Version}, and this server is {_running}"
                    : "Update check: no release has been published yet");
            }
            _available = available;
        }
        return next;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Yield();
            if (_config.UpdateCheck)
            {
                _log.Info("Update check: GitHub Releases, now and once a day (ARMARIA_UPDATE_CHECK=off turns it off)");
                while (!stoppingToken.IsCancellationRequested)
                {
                    TimeSpan wait = RetryInterval;
                    try
                    {
                        wait = await CheckOnce(stoppingToken).ConfigureAwait(false);
                    }
                    catch (Exception e) when (e is not OperationCanceledException && e is not OutOfMemoryException)
                    {
                        _log.Error("Checking for a newer release failed; it's tried again in an hour.", e);
                    }
                    await Task.Delay(wait, _time, stoppingToken).ConfigureAwait(false);
                }
            }
            else
            {
                _log.Info("Update check: off (ARMARIA_UPDATE_CHECK)");
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}

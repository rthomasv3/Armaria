using System;
using System.IO;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Migrations;
using Armaria.Server.Logging;
using Armaria.Server.Storage;

namespace Armaria.Server;

internal static class Program
{
    private static int Main(string[] args)
    {
        int exitCode = 0;
        ServerConfig config = ServerConfig.FromEnvironment();

        // First, so even a failed start lands in the log file. Disposed last, which writes
        // out anything still queued.
        using LogService log = new LogService(config, new FileSystem(), TimeProvider.System, Console.Out);
        log.Info($"Armaria {ServerVersion.Current} starting: data in {config.DataDirectory}, time zone {TimeZoneInfo.Local.Id}, "
            + $"log level {LogLine.Name(config.LogLevel)}, keeping {config.LogRetentionDays} days of logs, "
            + (config.ScanIntervalMinutes == 0 ? "scheduled scans off" : $"scanning every {config.ScanIntervalMinutes} minutes"));
        foreach (string warning in config.Warnings)
        {
            log.Warn(warning);
        }
        WarnIfTimeZoneMissing(log);

        try
        {
            // Explicit provider init: the reflection-based auto-init isn't AOT-reliable.
            SQLitePCL.Batteries_V2.Init();
            Directory.CreateDirectory(config.DataDirectory);

            // Fail fast on a broken database: a crash loop in Docker is the visible error.
            ConnectionManager connectionManager = new ConnectionManager();
            string schemaChange = connectionManager.Open(config.DatabasePath, MigrationSet.All()).Summary();
            if (schemaChange != null)
            {
                // A new database, or an upgrade: worth a line when someone reports a problem.
                log.Info(schemaChange);
            }

            ServerApp.Create(config, connectionManager, log, args).Run();
        }
        catch (DatabaseTooNewException e)
        {
            // An older version started on a newer one's data: the message says what to do,
            // and a stack trace would only bury it.
            log.Error(e.Message);
            exitCode = 1;
        }
        catch (Exception e)
        {
            log.Error("Armaria stopped because of an error.", e);
            exitCode = 1;
        }
        return exitCode;
    }

    // .NET falls back to UTC without a word when TZ names a zone it can't find.
    private static void WarnIfTimeZoneMissing(LogService log)
    {
        string zone = Environment.GetEnvironmentVariable("TZ")?.Trim().TrimStart(':');
        if (!string.IsNullOrEmpty(zone) && !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _))
        {
            log.Warn($"TZ is \"{zone}\", but that time zone wasn't found; log times are in UTC.");
        }
    }
}

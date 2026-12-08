using System;
using System.Runtime.CompilerServices;

namespace Armaria.IntegrationTests;

internal static class TestSetup
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        // Same explicit SQLite provider init as Program.Main.
        SQLitePCL.Batteries_V2.Init();

        // Every test boots its own host; with config reload on, each one adds file
        // watchers and parallel tests exhaust the inotify instance limit (128 by default
        // on Linux). Tests never edit config files, so reload is pointless here.
        Environment.SetEnvironmentVariable("DOTNET_hostBuilder__reloadConfigOnChange", "false");
    }
}

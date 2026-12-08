using System.Runtime.CompilerServices;

namespace Armaria.UnitTests;

internal static class TestSetup
{
    // Same explicit SQLite provider init as Program.Main.
    [ModuleInitializer]
    internal static void InitializeSqliteProvider()
    {
        SQLitePCL.Batteries_V2.Init();
    }
}

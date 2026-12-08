using System.Reflection;

namespace Armaria.Server;

// The app's version: <Version> from src/Directory.Build.props, with "+<commit>" for any
// build but a release (src/Directory.Build.targets).
public static class ServerVersion
{
    public static string Current { get; } =
        typeof(ServerVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
}

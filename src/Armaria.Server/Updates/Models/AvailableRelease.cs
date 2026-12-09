namespace Armaria.Server.Updates.Models;

// A full release newer than the version this server is running.
public sealed class AvailableRelease
{
    // "1.2.0".
    public string Version { get; set; }
    // The page with its release notes.
    public string Url { get; set; }
}

namespace Armaria.Server.Services.Models;

// One error the web app reports about itself, as sent: nothing in it is trusted.
public sealed class ClientErrorReport
{
    // "TypeError: undefined is not an object".
    public string Message { get; set; }
    // The stack as the browser gives it, one frame a line.
    public string Stack { get; set; }
    // What caught it: "uncaught error", "navigation error", or a sentence from the code.
    public string Source { get; set; }
    // The page's path (no query).
    public string Page { get; set; }
    // The web app's own version, which can be behind the server's.
    public string Version { get; set; }
    // The window's size, "1032x1376".
    public string Screen { get; set; }
    // Running as an installed app, not in a browser tab.
    public bool Installed { get; set; }
    // When it happened by the device's clock (Unix ms): reports wait on the device while
    // the server can't be reached.
    public long? At { get; set; }
}

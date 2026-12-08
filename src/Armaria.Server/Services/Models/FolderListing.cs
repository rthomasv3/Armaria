using System.Collections.Generic;

namespace Armaria.Server.Services.Models;

public enum FolderListStatus
{
    Success,
    // Not an absolute path.
    InvalidPath,
    NotFound,
    // It exists but the server can't list it (permissions, a share that's gone away).
    Unreadable,
}

// One folder's subfolders, for Add library's folder browser.
public sealed class FolderListing
{
    public FolderListStatus Status { get; set; }
    // The folder listed, normalized ("/library/Books").
    public string Path { get; set; }
    // Its parent, or null at the top ("/").
    public string Parent { get; set; }
    // Subfolder names, sorted; hidden ones (starting with ".") left out.
    public List<string> Folders { get; set; } = new List<string>();
}

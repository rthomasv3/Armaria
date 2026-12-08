using System.Collections.Generic;

namespace Armaria.Server.Scanning.Models;

// One book as the naming convention groups it.
public sealed class FoundBook
{
    // Identifies the book within a scan: the folder's path for a folder book, the file's
    // path for a file that doesn't match its folder.
    public string Key { get; set; }
    // The folder name or file name: only a hint, used when the file has no title.
    public string TitleHint { get; set; }
    // Comics libraries: where the book belongs (series, series edition, numbers), as the naming
    // convention reads its first file. Null in Books libraries.
    public ComicName Comic { get; set; }
    // "Standard" first, then the others by name.
    public List<FoundEdition> Editions { get; set; } = new List<FoundEdition>();
}

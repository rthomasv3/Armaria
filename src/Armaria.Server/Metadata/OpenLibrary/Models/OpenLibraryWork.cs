using System.Collections.Generic;

namespace Armaria.Server.Metadata.OpenLibrary.Models;

// A work's genres and subjects from search.json.
public sealed class OpenLibraryWork
{
    public string Key { get; set; }

    // author_name, as Open Library names them (sometimes in the original script).
    public List<string> Authors { get; } = new List<string>();

    // search.json's genre_name plus "genre:" subjects with the prefix removed.
    public List<string> Genres { get; } = new List<string>();

    // Plain subjects; other prefixed ones (award:, nyt:, form:, series:...) are dropped.
    public List<string> Subjects { get; } = new List<string>();
}

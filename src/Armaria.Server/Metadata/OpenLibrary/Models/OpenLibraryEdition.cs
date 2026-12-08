using System.Collections.Generic;

namespace Armaria.Server.Metadata.OpenLibrary.Models;

// The parts of an Open Library edition record we use (Books API, jscmd=details).
public sealed class OpenLibraryEdition
{
    public string Key { get; set; }
    public string WorkKey { get; set; }
    public string Title { get; set; }
    public string Subtitle { get; set; }
    // isbn_13 then isbn_10, as listed.
    public List<string> Isbns { get; } = new List<string>();
    public string Series { get; set; }
    // Free-text roles ("Translator") as Open Library writes them.
    public List<(string Name, string Role)> Contributors { get; } = new List<(string, string)>();
    public string Description { get; set; }
    public string Publisher { get; set; }
    public int? PublishYear { get; set; }
    public int? PageCount { get; set; }
    public long? CoverId { get; set; }
    // Every cover on the record (deleted -1 entries skipped); CoverId is the first.
    public List<long> CoverIds { get; } = new List<long>();
}

using System.Collections.Generic;

namespace Armaria.Server.Services.Models;

// What the person adding a file said it is, used for a new book in place of what the file
// says: the title, the authors (the file's other contributors, such as an illustrator, are
// kept) and the series.
public sealed class ImportDetails
{
    public string Title { get; set; }
    public List<string> Authors { get; set; } = new List<string>();
    public List<SeriesEdit> Series { get; set; } = new List<SeriesEdit>();
}

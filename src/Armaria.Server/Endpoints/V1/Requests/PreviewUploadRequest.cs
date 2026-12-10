using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Requests;

[GaldrJsonSerializable]
public sealed class PreviewUploadRequest
{
    // Set when the file is meant for a book that's there (Add a file on its page): the book's
    // own name and folder are used, whatever the fields say.
    public long? BookId { get; set; }
    // What identifies the file, as the uploader has it now. Null: the file's own details.
    public UploadFieldsRequest Fields { get; set; }
}

// Books libraries use title, authors and series; Comics libraries comicSeries, kind and
// number. Both take an edition.
[GaldrJsonSerializable]
public sealed class UploadFieldsRequest
{
    public string Title { get; set; }
    // The first one names the folder.
    public List<string> Authors { get; set; }
    public List<SeriesRequest> Series { get; set; }
    // Empty for the usual edition.
    public string Edition { get; set; }
    public string ComicSeries { get; set; }
    // "volume", "chapter", "issue" or "none" (a one-shot or a Special); empty = none.
    public string Kind { get; set; }
    // "3", "10.5"; not used with kind none.
    public string Number { get; set; }
}

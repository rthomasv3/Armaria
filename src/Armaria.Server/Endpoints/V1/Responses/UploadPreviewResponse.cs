using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// An uploaded file, read: what it is, the fields that identify it, and what adding it with
// those fields would do.
[GaldrJsonSerializable]
public sealed class UploadPreviewResponse
{
    // "epub", "azw3", "mobi", "cbz", "pdf": what the file really is. Null when it couldn't
    // be read.
    public string Format { get; set; }
    // The file's own cover, made small; null when it has none.
    public UploadCoverResponse Cover { get; set; }
    public UploadFieldsResponse Fields { get; set; }
    public UploadOutcomeResponse Outcome { get; set; }
}

[GaldrJsonSerializable]
public sealed class UploadCoverResponse
{
    public string Url { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
}

// The fields the outcome was worked out from: the ones sent, tidied, or the file's own.
[GaldrJsonSerializable]
public sealed class UploadFieldsResponse
{
    public string Title { get; set; }
    public List<string> Authors { get; set; }
    public List<UploadSeriesResponse> Series { get; set; }
    public string Edition { get; set; }
    public string ComicSeries { get; set; }
    // "volume", "chapter", "issue" or "none".
    public string Kind { get; set; }
    public string Number { get; set; }
}

[GaldrJsonSerializable]
public sealed class UploadSeriesResponse
{
    public string Name { get; set; }
    public double? Position { get; set; }
}

[GaldrJsonSerializable]
public sealed class UploadOutcomeResponse
{
    // "add": ready to be added. "ask": something is still needed (a title, a number, an
    // edition name). "stop": nothing to add.
    public string Kind { get; set; }
    // Which case: new-book, another-format, another-edition, separate-book, new-series,
    // new-in-series, one-shot, special; needs-title, needs-series, needs-number,
    // needs-edition, name-taken, name-unusable; duplicate, cant-add.
    public string Code { get; set; }
    // The line to show ("Another format of Dune"), and an optional second sentence.
    public string Title { get; set; }
    public string Detail { get; set; }
    // Where the file would be saved, inside the library's folder; null until the fields can
    // name it.
    public string Path { get; set; }
    // An edition name is asked for, or was given: the edition field belongs on screen.
    public bool NeedsEdition { get; set; }
    // The book the file joins, or the one that already has this very file.
    public UploadBookResponse Book { get; set; }
}

[GaldrJsonSerializable]
public sealed class UploadBookResponse
{
    public long Id { get; set; }
    public string Title { get; set; }
}

using System.Collections.Generic;
using GaldrJson;

namespace Armaria.Server.Endpoints.V1.Responses;

// A dictionary lookup: the selection as looked up and an entry per headword; no entries
// when nothing was found.
[GaldrJsonSerializable]
public sealed class DefinitionResponse
{
    public string Word { get; set; }
    public List<DefinitionEntryResponse> Entries { get; set; }
}

[GaldrJsonSerializable]
public sealed class DefinitionEntryResponse
{
    public string Headword { get; set; }
    public List<DefinitionGroupResponse> Groups { get; set; }
}

// One part of speech (noun, verb, adjective, adverb), its senses the most common first.
[GaldrJsonSerializable]
public sealed class DefinitionGroupResponse
{
    public string PartOfSpeech { get; set; }
    public List<DefinitionSenseResponse> Senses { get; set; }
}

[GaldrJsonSerializable]
public sealed class DefinitionSenseResponse
{
    public string Definition { get; set; }
    public List<string> Examples { get; set; }
}

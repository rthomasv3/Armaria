using System.Collections.Generic;

namespace Armaria.Server.Services.Models;

public enum DictionaryStatus
{
    Success,
    // Nothing to look up, more than DictionaryService.MaxWords words, or too long.
    InvalidWord,
    // The dictionary database is missing.
    Unavailable,
}

// A lookup: the selection as looked up, and an entry per headword (none when nothing was
// found): the selected word first when it's a headword, then its base forms.
public sealed class DictionaryResult
{
    public DictionaryStatus Status { get; set; }
    public string Word { get; set; }
    public List<DictionaryEntry> Entries { get; set; }
}

public sealed class DictionaryEntry
{
    // As written in a book: "human race", not WordNet's "human_race".
    public string Headword { get; set; }
    public List<DictionaryGroup> Groups { get; set; }
}

// One part of speech of a headword, its senses the most common first.
public sealed class DictionaryGroup
{
    // noun, verb, adjective or adverb.
    public string PartOfSpeech { get; set; }
    public List<DictionarySense> Senses { get; set; }
}

public sealed class DictionarySense
{
    public string Definition { get; set; }
    // Without their quotes; an attribution follows a dash ("… — Thomas Paine").
    public List<string> Examples { get; set; }
}

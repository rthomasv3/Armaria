namespace Armaria.Server.DataAccess.Data;

// One WordNet sense of a headword:
// its part of speech and the definition as WordNet stores it, examples included.
public sealed class SenseData
{
    // WordNet's letter: n, v, a, s (an adjective satellite) or r.
    public string PartOfSpeech { get; set; }
    // The gloss: the definition, then its "quoted" examples, separated by "; ".
    public string Gloss { get; set; }
    // How often the sense was seen in WordNet's tagged texts; the most common sense first.
    public int TagCount { get; set; }
}

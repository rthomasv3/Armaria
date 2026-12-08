using System.Collections.Generic;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.DataAccess.Abstractions;

// The reader's dictionary: WordNet 3.1, a read-only database that ships with the server
// (Dictionary/wordnet.sqlite). Lemmas are stored as WordNet writes them: multi-word ones
// with underscores ("human_race"), proper nouns capitalized.
public interface IDictionaryRepository
{
    // False when the database file is missing (a development run from an odd folder).
    bool Available { get; }

    // The stored lemmas matching a form, ignoring case ("Possession" finds "possession").
    List<string> FindLemmas(string form);

    // The lemmas WordNet lists for an irregular form ("ran" -> "run", "geese" -> "goose").
    List<string> IrregularLemmas(string form);

    // A lemma's senses, the most common first.
    List<SenseData> Senses(string lemma);
}

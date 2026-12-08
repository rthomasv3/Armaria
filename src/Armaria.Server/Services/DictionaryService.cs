using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

// Looks a selection up in WordNet: one entry per headword ("saw" gives saw, then see), from
// the selection itself, WordNet's irregular forms and the regular endings, each gloss split into its definition and examples.
public sealed partial class DictionaryService : IDictionaryService
{
    // WordNet has phrases ("human race", "fall of night"); longer selections aren't looked up.
    public const int MaxWords = 3;
    public const int MaxLength = 60;

    private readonly IDictionaryRepository _repository;

    public DictionaryService(IDictionaryRepository repository)
    {
        _repository = repository;
    }

    public DictionaryResult Lookup(string text)
    {
        string word = Clean(text);
        DictionaryResult result = new DictionaryResult { Word = word, Entries = new List<DictionaryEntry>() };
        if (word == null)
        {
            result.Status = DictionaryStatus.InvalidWord;
        }
        else if (!_repository.Available)
        {
            result.Status = DictionaryStatus.Unavailable;
        }
        else
        {
            result.Status = DictionaryStatus.Success;
            List<string> seen = new List<string>();
            foreach ((string lemma, string[] partsOfSpeech) in Headwords(word.Replace(' ', '_')))
            {
                if (seen.Contains(lemma))
                {
                    continue;
                }
                List<SenseData> senses = _repository.Senses(lemma);
                // A regular ending only counts when the base form can take it: "united" is
                // unite (a verb), not unit.
                if (partsOfSpeech != null && !senses.Any(s => partsOfSpeech.Contains(PartOfSpeech(s.PartOfSpeech))))
                {
                    continue;
                }
                seen.Add(lemma);
                if (senses.Count > 0)
                {
                    result.Entries.Add(Entry(lemma, senses));
                }
            }
        }
        return result;
    }

    // The selection as a word or phrase: curly apostrophes straightened, spaces collapsed,
    // punctuation around it and a possessive 's dropped. Null when it isn't one.
    public static string Clean(string text)
    {
        string word = null;
        if (text != null)
        {
            string[] parts = text.Replace('’', '\'').Replace('‘', '\'')
                .Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            string joined = string.Join(' ', parts);
            int start = 0;
            int end = joined.Length;
            while (start < end && !char.IsLetterOrDigit(joined[start]))
            {
                start++;
            }
            while (end > start && !char.IsLetterOrDigit(joined[end - 1]))
            {
                end--;
            }
            joined = joined[start..end];
            if (joined.Length > 3 && joined.EndsWith("'s", StringComparison.OrdinalIgnoreCase))
            {
                joined = joined[..^2];
            }
            int words = joined.Length == 0 ? 0 : joined.Split(' ').Length;
            if (words is > 0 and <= MaxWords && joined.Length <= MaxLength && joined.Any(char.IsLetter))
            {
                word = joined;
            }
        }
        return word;
    }

    // Candidate headwords in order, each with the parts of speech its ending needs (null:
    // any). The form itself, then WordNet's irregular forms, then the regular endings.
    private IEnumerable<(string Lemma, string[] PartsOfSpeech)> Headwords(string form)
    {
        foreach (string lemma in _repository.FindLemmas(form))
        {
            yield return (lemma, null);
        }
        foreach (string lemma in _repository.IrregularLemmas(form))
        {
            yield return (lemma, null);
        }
        if (!form.Contains('_'))
        {
            foreach ((string candidate, string[] partsOfSpeech) in RegularBases(form))
            {
                foreach (string lemma in _repository.FindLemmas(candidate))
                {
                    yield return (lemma, partsOfSpeech);
                }
            }
        }
    }

    private static readonly string[] Verb = { "verb" };
    private static readonly string[] NounOrVerb = { "noun", "verb" };
    private static readonly string[] Adjective = { "adjective", "adverb" };

    // Base forms for the regular endings -ing, -ed, -s / -es / -ies, -er and -est, with a
    // doubled consonant undone (running, stopped, bigger) and a dropped e put back (making).
    private static List<(string, string[])> RegularBases(string word)
    {
        List<(string, string[])> bases = new List<(string, string[])>();
        string lower = word.ToLowerInvariant();
        if (lower.EndsWith("ing") && lower.Length > 5)
        {
            string stem = word[..^3];
            bases.Add((stem, Verb));
            if (Doubled(lower, 3))
            {
                bases.Add((word[..^4], Verb));
            }
            bases.Add((stem + "e", Verb));
        }
        else if (lower.EndsWith("ed") && lower.Length > 4)
        {
            bases.Add((word[..^1], Verb));
            bases.Add((word[..^2], Verb));
            if (Doubled(lower, 2))
            {
                bases.Add((word[..^3], Verb));
            }
            if (lower.EndsWith("ied"))
            {
                bases.Add((word[..^3] + "y", Verb));
            }
        }
        else if (lower.EndsWith('s') && !lower.EndsWith("ss") && lower.Length > 3)
        {
            bases.Add((word[..^1], NounOrVerb));
            if (lower.EndsWith("es") && lower.Length > 4)
            {
                bases.Add((word[..^2], NounOrVerb));
            }
            if (lower.EndsWith("ies") && lower.Length > 5)
            {
                bases.Add((word[..^3] + "y", NounOrVerb));
            }
        }
        else if ((lower.EndsWith("er") || lower.EndsWith("est")) && lower.Length > 4)
        {
            int ending = lower.EndsWith("er") ? 2 : 3;
            string stem = word[..^ending];
            bases.Add((stem, Adjective));
            if (Doubled(lower, ending))
            {
                bases.Add((word[..^(ending + 1)], Adjective));
            }
            bases.Add((stem + "e", Adjective));
            if (stem.EndsWith('i'))
            {
                bases.Add((stem[..^1] + "y", Adjective));
            }
        }
        return bases;
    }

    // Whether the two letters before an ending are the same consonant (runn-ing).
    private static bool Doubled(string lower, int ending)
    {
        int i = lower.Length - ending - 1;
        return i > 0 && lower[i] == lower[i - 1] && !"aeiou".Contains(lower[i]);
    }

    private static DictionaryEntry Entry(string lemma, List<SenseData> senses)
    {
        // The parts of speech in the order of their most common sense (senses come sorted).
        List<DictionaryGroup> groups = new List<DictionaryGroup>();
        foreach (SenseData sense in senses)
        {
            string partOfSpeech = PartOfSpeech(sense.PartOfSpeech);
            DictionaryGroup group = groups.FirstOrDefault(g => g.PartOfSpeech == partOfSpeech);
            if (group == null)
            {
                group = new DictionaryGroup { PartOfSpeech = partOfSpeech, Senses = new List<DictionarySense>() };
                groups.Add(group);
            }
            DictionarySense split = Split(sense.Gloss);
            if (split.Definition.Length > 0 && !group.Senses.Any(s => s.Definition == split.Definition))
            {
                group.Senses.Add(split);
            }
        }
        groups.RemoveAll(g => g.Senses.Count == 0);
        return new DictionaryEntry { Headword = lemma.Replace('_', ' '), Groups = groups };
    }

    private static string PartOfSpeech(string letter)
    {
        return letter switch
        {
            "n" => "noun",
            "v" => "verb",
            "a" or "s" => "adjective",
            "r" => "adverb",
            _ => "other",
        };
    }

    // A gloss is the definition, then "quoted" examples after "; ", some with an attribution
    // ("..."- Henry Miller). An example may itself hold "; ", so the examples are read as
    // quoted strings, not split. A remark in brackets after them joins the definition.
    public static DictionarySense Split(string gloss)
    {
        int at = gloss.IndexOf("; \"", StringComparison.Ordinal);
        string definition = at < 0 ? gloss : gloss[..at];
        List<string> examples = new List<string>();
        if (at >= 0)
        {
            string rest = gloss[(at + 2)..];
            foreach (Match match in ExamplePattern().Matches(rest))
            {
                string example = match.Groups[1].Value.Trim();
                if (match.Groups[2].Success)
                {
                    example += " — " + match.Groups[2].Value.Trim();
                }
                if (example.Length > 0)
                {
                    examples.Add(Curly(example));
                }
            }
            foreach (string remark in ExamplePattern().Replace(rest, ";").Split(';'))
            {
                string trimmed = remark.Trim();
                if (trimmed.StartsWith('(') && trimmed.EndsWith(')'))
                {
                    definition += " " + trimmed;
                }
            }
        }
        return new DictionarySense { Definition = Curly(definition.Trim()), Examples = examples };
    }

    // WordNet's `quoted' phrases, "quoted" words and straight apostrophes, as a book prints them.
    public static string Curly(string text)
    {
        string curly = BacktickPattern().Replace(text, "‘$1’");
        curly = DoubleQuotePattern().Replace(curly, "“$1”");
        StringBuilder builder = new StringBuilder(curly);
        builder.Replace('\'', '’');
        return builder.ToString();
    }

    [GeneratedRegex("\"([^\"]*)\"(?:\\s*-+\\s*([^;\"]*[^;\"\\s]))?")]
    private static partial Regex ExamplePattern();

    [GeneratedRegex("`([^'`]*)'")]
    private static partial Regex BacktickPattern();

    [GeneratedRegex("\"([^\"]*)\"")]
    private static partial Regex DoubleQuotePattern();
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Armaria.Server.Metadata.OpenLibrary.Models;

namespace Armaria.Server.Metadata.OpenLibrary;

// Reads Open Library's JSON with JsonDocument rather than GaldrJson: its shapes vary
// (a description is a string or {"type", "value"}) and the Books API is keyed by the
// requested ISBN, neither of which generated serializers can express. Throws JsonException
// on malformed JSON.
public static partial class OpenLibraryParser
{
    // /api/books?bibkeys=ISBN:a,OLID:OL1M&jscmd=details&format=json, keyed by what follows
    // the bibkey's prefix (the ISBN, or the edition id). Unknown keys are simply absent.
    public static Dictionary<string, OpenLibraryEdition> ParseBooksDetails(string json)
    {
        Dictionary<string, OpenLibraryEdition> editions = new Dictionary<string, OpenLibraryEdition>();
        using (JsonDocument document = JsonDocument.Parse(json))
        {
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty entry in document.RootElement.EnumerateObject())
                {
                    int colon = entry.Name.IndexOf(':');
                    if (colon > 0 && colon < entry.Name.Length - 1
                        && entry.Value.ValueKind == JsonValueKind.Object
                        && entry.Value.TryGetProperty("details", out JsonElement details)
                        && details.ValueKind == JsonValueKind.Object)
                    {
                        editions[entry.Name.Substring(colon + 1)] = ReadEdition(details);
                    }
                }
            }
        }
        return editions;
    }

    // search.json?q=key:(...)&fields=key,subject,genre_name, keyed by work key.
    public static Dictionary<string, OpenLibraryWork> ParseWorkSearch(string json)
    {
        Dictionary<string, OpenLibraryWork> works = new Dictionary<string, OpenLibraryWork>(StringComparer.Ordinal);
        using (JsonDocument document = JsonDocument.Parse(json))
        {
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("docs", out JsonElement docs)
                && docs.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement doc in docs.EnumerateArray())
                {
                    string key = String(doc, "key");
                    if (key != null)
                    {
                        OpenLibraryWork work = new OpenLibraryWork { Key = key };
                        foreach (string author in Strings(doc, "author_name"))
                        {
                            AddDistinct(work.Authors, author);
                        }
                        foreach (string name in Strings(doc, "genre_name"))
                        {
                            AddDistinct(work.Genres, name);
                        }
                        foreach (string subject in Strings(doc, "subject"))
                        {
                            AddSubject(work, subject);
                        }
                        works[key] = work;
                    }
                }
            }
        }
        return works;
    }

    // search.json with editions: Identify's candidates, in Open Library's order. Works
    // without an edition can't be applied and are skipped.
    public static List<OpenLibraryCandidate> ParseCandidates(string json)
    {
        List<OpenLibraryCandidate> candidates = new List<OpenLibraryCandidate>();
        using (JsonDocument document = JsonDocument.Parse(json))
        {
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("docs", out JsonElement docs)
                && docs.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement doc in docs.EnumerateArray())
                {
                    JsonElement edition = default;
                    bool hasEdition = doc.ValueKind == JsonValueKind.Object
                        && doc.TryGetProperty("editions", out JsonElement editions)
                        && editions.ValueKind == JsonValueKind.Object
                        && editions.TryGetProperty("docs", out JsonElement editionDocs)
                        && editionDocs.ValueKind == JsonValueKind.Array
                        && editionDocs.GetArrayLength() > 0
                        && (edition = editionDocs[0]).ValueKind == JsonValueKind.Object;
                    string editionKey = hasEdition ? String(edition, "key") : null;
                    if (editionKey != null)
                    {
                        OpenLibraryCandidate candidate = new OpenLibraryCandidate
                        {
                            EditionKey = editionKey,
                            Title = String(edition, "title") ?? String(doc, "title"),
                            Subtitle = String(edition, "subtitle"),
                            CoverId = FirstPositive(edition, "cover_i"),
                        };
                        foreach (string author in Strings(doc, "author_name"))
                        {
                            AddDistinct(candidate.Authors, author);
                        }
                        foreach (string publisher in Strings(edition, "publisher"))
                        {
                            candidate.Publisher = publisher.Trim();
                            break;
                        }
                        candidate.PublishYear = FirstYear(edition, "publish_year");
                        candidate.Isbns.AddRange(Strings(edition, "isbn"));
                        candidates.Add(candidate);
                    }
                }
            }
        }
        return candidates;
    }

    // Open Library's free-text contributor roles as MARC relator codes; anything not on the
    // list is a contributor (ctb). Null for "Author name as appears on this edition" and
    // other author roles, which repeat the authors.
    public static string MapRole(string role)
    {
        string mapped = "ctb";
        string value = role?.Trim().ToLowerInvariant() ?? "";
        if (value.Contains("author"))
        {
            mapped = null;
        }
        else if (value.StartsWith("translat"))
        {
            mapped = "trl";
        }
        else if (value.StartsWith("illustrat"))
        {
            mapped = "ill";
        }
        else if (value.StartsWith("cover"))
        {
            mapped = "cov";
        }
        else if (value.StartsWith("letter"))
        {
            mapped = "ltr";
        }
        else if (value.Contains("editor"))
        {
            mapped = "edt";
        }
        else if (value.StartsWith("color") || value.StartsWith("colour"))
        {
            mapped = "clr";
        }
        else if (value == "artist" || value == "art")
        {
            mapped = "art";
        }
        else if (value.StartsWith("pencil"))
        {
            mapped = "pnc";
        }
        else if (value.StartsWith("ink"))
        {
            mapped = "ink";
        }
        return mapped;
    }

    // A best guess at a free-text series: "The Mistborn Saga #1", "Remembrance of Earth's
    // Past, Book 1", "ONE PIECE (English) (1)" and "Discworld ; 3" give a name and a
    // position; anything else is a name with no position. Only used when a book has no
    // series at all.
    public static (string Name, double? Position) ParseSeries(string series)
    {
        string name = series?.Trim();
        double? position = null;
        if (!string.IsNullOrEmpty(name))
        {
            Match numbered = SeriesNumber().Match(name);
            if (numbered.Success)
            {
                name = numbered.Groups[1].Value;
                Group number = numbered.Groups[2].Success ? numbered.Groups[2] : numbered.Groups[3];
                position = double.Parse(number.Value, NumberStyles.Float, CultureInfo.InvariantCulture);
            }
            name = name.TrimEnd(' ', ',', ';', ':', '-');
        }
        return string.IsNullOrEmpty(name) ? (null, null) : (name, position);
    }

    // /works/{id}.json: its covers (deleted -1 entries skipped).
    public static List<long> ParseWorkCovers(string json)
    {
        List<long> covers = new List<long>();
        using (JsonDocument document = JsonDocument.Parse(json))
        {
            covers.AddRange(CoverIds(document.RootElement));
        }
        return covers;
    }

    // /works/{id}.json: just its description.
    public static string ParseWorkDescription(string json)
    {
        string description = null;
        using (JsonDocument document = JsonDocument.Parse(json))
        {
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                description = Text(document.RootElement, "description");
            }
        }
        return description;
    }

    // The first four-digit year in Open Library's free-text dates: "August 31st 2010",
    // "June 2003", "2014-11-11", "20 Luglio 2026".
    public static int? ParseYear(string date)
    {
        int? year = null;
        if (date != null)
        {
            Match match = FourDigits().Match(date);
            if (match.Success)
            {
                int value = int.Parse(match.Value, NumberStyles.None, CultureInfo.InvariantCulture);
                if (value >= 1000 && value <= 2999)
                {
                    year = value;
                }
            }
        }
        return year;
    }

    // "genre:adventure" is a genre, "Pirates" a plain subject; other lowercase prefixes
    // ("award:hugo_award=2015", "nyt:...", "form:manga", "intended public:shōnen") are
    // Open Library's internal facets and are dropped. A colon followed by a space is
    // ordinary text ("Cultural Revolution (China : 1966-1976)").
    private static void AddSubject(OpenLibraryWork work, string subject)
    {
        Match prefix = FacetPrefix().Match(subject);
        if (!prefix.Success)
        {
            AddDistinct(work.Subjects, subject);
        }
        else if (prefix.Groups[1].Value == "genre")
        {
            AddDistinct(work.Genres, subject.Substring(prefix.Length).Replace('_', ' '));
        }
    }

    private static void AddDistinct(List<string> values, string value)
    {
        string trimmed = value?.Trim();
        if (!string.IsNullOrEmpty(trimmed)
            && !values.Exists(existing => string.Equals(existing, trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            values.Add(trimmed);
        }
    }

    private static OpenLibraryEdition ReadEdition(JsonElement details)
    {
        OpenLibraryEdition edition = new OpenLibraryEdition
        {
            Key = String(details, "key"),
            Description = Text(details, "description"),
            PublishYear = ParseYear(String(details, "publish_date")),
        };

        foreach (string publisher in Strings(details, "publishers"))
        {
            edition.Publisher = publisher.Trim();
            break;
        }

        edition.Title = String(details, "title");
        edition.Subtitle = String(details, "subtitle");
        edition.Isbns.AddRange(Strings(details, "isbn_13"));
        edition.Isbns.AddRange(Strings(details, "isbn_10"));
        foreach (string series in Strings(details, "series"))
        {
            edition.Series = series.Trim();
            break;
        }
        if (details.TryGetProperty("contributors", out JsonElement contributors) && contributors.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement contributor in contributors.EnumerateArray())
            {
                string name = String(contributor, "name");
                if (name != null)
                {
                    edition.Contributors.Add((name.Trim(), String(contributor, "role")));
                }
            }
        }

        if (details.TryGetProperty("number_of_pages", out JsonElement pages)
            && pages.ValueKind == JsonValueKind.Number
            && pages.TryGetInt32(out int pageCount) && pageCount > 0)
        {
            edition.PageCount = pageCount;
        }

        // Deleted covers stay in the list as -1.
        edition.CoverIds.AddRange(CoverIds(details));
        edition.CoverId = edition.CoverIds.Count > 0 ? edition.CoverIds[0] : null;

        if (details.TryGetProperty("works", out JsonElement works) && works.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement work in works.EnumerateArray())
            {
                edition.WorkKey = String(work, "key");
                if (edition.WorkKey != null)
                {
                    break;
                }
            }
        }
        return edition;
    }

    private static List<long> CoverIds(JsonElement element)
    {
        List<long> ids = new List<long>();
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty("covers", out JsonElement covers)
            && covers.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement cover in covers.EnumerateArray())
            {
                if (cover.ValueKind == JsonValueKind.Number && cover.TryGetInt64(out long id) && id > 0 && !ids.Contains(id))
                {
                    ids.Add(id);
                }
            }
        }
        return ids;
    }

    private static long? FirstPositive(JsonElement element, string name)
    {
        long? value = null;
        if (element.TryGetProperty(name, out JsonElement property) && property.ValueKind == JsonValueKind.Number
            && property.TryGetInt64(out long number) && number > 0)
        {
            value = number;
        }
        return value;
    }

    private static int? FirstYear(JsonElement element, string name)
    {
        int? year = null;
        if (element.TryGetProperty(name, out JsonElement property) && property.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in property.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out int value) && value >= 1000 && value <= 2999)
                {
                    year = value;
                    break;
                }
            }
        }
        return year;
    }

    private static string String(JsonElement element, string name)
    {
        string value = null;
        if (element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(name, out JsonElement property)
            && property.ValueKind == JsonValueKind.String)
        {
            value = property.GetString();
            if (string.IsNullOrWhiteSpace(value))
            {
                value = null;
            }
        }
        return value;
    }

    private static List<string> Strings(JsonElement element, string name)
    {
        List<string> values = new List<string>();
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement property) && property.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in property.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
                {
                    values.Add(item.GetString());
                }
            }
        }
        return values;
    }

    // Open Library text fields are either a plain string or {"type": "/type/text",
    // "value": "..."}. Already plain text with blank lines between paragraphs, which is how
    // descriptions are stored; only line endings and outer whitespace are tidied.
    private static string Text(JsonElement element, string name)
    {
        string text = null;
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement property))
        {
            if (property.ValueKind == JsonValueKind.String)
            {
                text = property.GetString();
            }
            else if (property.ValueKind == JsonValueKind.Object)
            {
                text = String(property, "value");
            }
        }
        text = text?.Replace("\r\n", "\n").Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    [GeneratedRegex(@"(?<!\d)\d{4}(?!\d)")]
    private static partial Regex FourDigits();

    [GeneratedRegex(@"^([a-z][a-z _]*):(?! )")]
    private static partial Regex FacetPrefix();

    // "... #1", "..., Book 1", "... Vol. 2", "... No. 3", "... ; 3", "... (1)" at the end.
    [GeneratedRegex(@"^(.*?)[\s,;:]*(?:(?:#|\b(?:no\.?|book|vol\.?|volume)|;)\s*(\d+(?:\.\d+)?)|\((\d+(?:\.\d+)?)\))\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex SeriesNumber();
}

namespace Armaria.UnitTests.Metadata;

// Real Open Library responses recorded on Nov 27, 2026, trimmed
// to the fields that matter and with long descriptions shortened. Kept in code rather than
// fixture files, like the rest of the unit tests' test data.
public static class OpenLibraryResponses
{
    public const string MistbornIsbn = "9780765311788";
    public const string ThreeBodyIsbn = "9780765377067";
    public const string MistbornWork = "/works/OL5738148W";
    public const string ThreeBodyWork = "/works/OL17267881W";

    // /api/books?bibkeys=ISBN:9780765311788,ISBN:9780765377067,ISBN:9798876543219&jscmd=details
    // (the last ISBN has no record and is simply absent). Mistborn's edition has its own
    // description; The Three-Body Problem's doesn't.
    public const string BooksDetails = """
        {"ISBN:9780765311788":{"bib_key":"ISBN:9780765311788","details":{"key":"/books/OL3418158M","title":"Mistborn","publishers":["Tor"],"publish_date":"2006","number_of_pages":541,"covers":[15134395,-1],"works":[{"key":"/works/OL5738148W"}],"series":["The Mistborn Saga #1"],"description":"Experiencing an epiphany within the most daunting prison of the monstrous Lord Ruler, half-Skaa Kelsier finds himself taking on the powers of a Mistborn."}},
         "ISBN:9780765377067":{"bib_key":"ISBN:9780765377067","details":{"key":"/books/OL25840917M","title":"The Three-Body Problem","isbn_13":["9780765377067"],"publishers":["Tor Books"],"publish_date":"2014-11-11","number_of_pages":400,"covers":[-1,9157544,9094212],"works":[{"key":"/works/OL17267881W"}],"contributors":[{"role":"Translator","name":"Ken Liu"}],"series":["Remembrance of Earth's Past, Book 1"]}}}
        """;

    // search.json?q=key:(...)&fields=key,subject,genre_name
    public const string WorkSearch = """
        {"numFound":3,"docs":[
         {"key":"/works/OL5738148W","genre_name":["Adventure"],"subject":["form:novel","series:The Mistborn Saga","genre:high fantasy","Fiction","Adventure","Magic","Thieves","Fantasía"]},
         {"key":"/works/OL17267881W","genre_name":["Sci-Fi","Fantasy"],"subject":["Hugo Award Winner","award:hugo_award=2015","Human-alien encounters","Fiction","Science fiction","nyt:trade-fiction-paperback=2020-09-27","Cultural Revolution (China : 1966-1976) fast (OCoLC)fst01352662","Fantasy"]},
         {"key":"/works/OL8215661W","genre_name":null,"subject":["franchise:ONE PIECE","series:ONE PIECE","form:manga","genre:adventure","genre:comedy drama","genre:science_fantasy","intended public:shōnen","universe:ONE PIECE","Pirates","Treasure troves"]}]}
        """;

    // /works/OL17267881W.json: the description as a {"type", "value"} object, with the CRLF
    // line endings Open Library really sends.
    public const string ThreeBodyWorkRecord = """
        {"key":"/works/OL17267881W","title":"三体","description":{"type":"/type/text","value":"Cixin Liu's trilogy-opening novel about first contact with aliens.\r\n\r\nSet against the backdrop of China's Cultural Revolution, a secret military project sends signals into space.\r\n"}}
        """;

    // /works/OL8215661W.json in the plain-string form.
    public const string OnePieceWorkRecord = """
        {"key":"/works/OL8215661W","title":"ONE PIECE 1","description":"  When Monkey D. Luffy accidentally gains the power to stretch like rubber, he sets off in search of the \"One Piece.\"  "}
        """;

    // search.json?title=The+Way+of+Kings&author=Sanderson&fields=...editions... (first two works).
    public const string CandidateSearch = """
        {"numFound":5,"docs":[
         {"key":"/works/OL15358691W","title":"The Way of Kings","author_name":["Brandon Sanderson"],"editions":{"numFound":20,"docs":[{"key":"/books/OL24383834M","title":"The Way of Kings","subtitle":null,"isbn":["0765326353","9780765326355"],"publisher":["Tor"],"publish_year":[2010],"cover_i":8890435}]}},
         {"key":"/works/OL22983697W","title":"The Way of Kings, Part One","author_name":["Brandon Sanderson"],"editions":{"numFound":2,"docs":[{"key":"/books/OL34798664M","title":"Way of Kings Part One","subtitle":null,"isbn":["9781473233287","1473233283"],"publisher":["Orion Publishing Group, Limited","Gollancz"],"publish_year":[2022],"cover_i":13714210}]}},
         {"key":"/works/OL1W","title":"No editions","author_name":["Nobody"],"editions":{"numFound":0,"docs":[]}}]}
        """;

    // /api/books?bibkeys=OLID:OL3418158M&jscmd=details (Mistborn by edition key).
    public const string RecordByKey = """
        {"OLID:OL3418158M":{"bib_key":"OLID:OL3418158M","details":{"key":"/books/OL3418158M","title":"Mistborn","subtitle":"The Final Empire","isbn_10":["076531178X"],"publishers":["Tor"],"publish_date":"2006","number_of_pages":541,"covers":[15134395,-1],"works":[{"key":"/works/OL5738148W"}],"series":["The Mistborn Saga #1"],"description":"Kelsier and Vin."}}}
        """;
}

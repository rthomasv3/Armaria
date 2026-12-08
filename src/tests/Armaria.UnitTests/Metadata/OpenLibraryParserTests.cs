using System.Collections.Generic;
using System.Text.Json;
using Armaria.Server.Metadata.OpenLibrary;
using Armaria.Server.Metadata.OpenLibrary.Models;
using Xunit;

namespace Armaria.UnitTests.Metadata;

public sealed class OpenLibraryParserTests
{
    [Fact]
    public void BooksDetails_AreKeyedByIsbn()
    {
        Dictionary<string, OpenLibraryEdition> editions = OpenLibraryParser.ParseBooksDetails(OpenLibraryResponses.BooksDetails);

        Assert.Equal(2, editions.Count);
        OpenLibraryEdition mistborn = editions[OpenLibraryResponses.MistbornIsbn];
        Assert.Equal("/books/OL3418158M", mistborn.Key);
        Assert.Equal(OpenLibraryResponses.MistbornWork, mistborn.WorkKey);
        Assert.StartsWith("Experiencing an epiphany", mistborn.Description);
        Assert.Equal("Tor", mistborn.Publisher);
        Assert.Equal(2006, mistborn.PublishYear);
        Assert.Equal(541, mistborn.PageCount);
        Assert.Equal(15134395, mistborn.CoverId);
    }

    [Fact]
    public void BooksDetails_SkipDeletedCovers_AndLeaveMissingFieldsEmpty()
    {
        OpenLibraryEdition threeBody = OpenLibraryParser.ParseBooksDetails(OpenLibraryResponses.BooksDetails)[OpenLibraryResponses.ThreeBodyIsbn];

        Assert.Equal(9157544, threeBody.CoverId);   // the -1 before it is a deleted cover
        Assert.Null(threeBody.Description);
        Assert.Equal(2014, threeBody.PublishYear);
    }

    [Fact]
    public void BooksDetails_EmptyOrOddShapes()
    {
        Assert.Empty(OpenLibraryParser.ParseBooksDetails("{}"));
        Assert.Empty(OpenLibraryParser.ParseBooksDetails("[]"));

        Dictionary<string, OpenLibraryEdition> sparse = OpenLibraryParser.ParseBooksDetails(
            """{"ISBN:1":{"details":{"covers":[-1],"number_of_pages":"many","publishers":[]}},"OLID:OL2M":{"preview":"noview"},"nokey":{"details":{}}}""");

        OpenLibraryEdition edition = Assert.Single(sparse).Value;
        Assert.Null(edition.CoverId);
        Assert.Null(edition.PageCount);
        Assert.Null(edition.Publisher);
        Assert.Null(edition.WorkKey);
    }

    [Fact]
    public void WorkSearch_SplitsGenresSubjectsAndFacets()
    {
        Dictionary<string, OpenLibraryWork> works = OpenLibraryParser.ParseWorkSearch(OpenLibraryResponses.WorkSearch);

        OpenLibraryWork mistborn = works[OpenLibraryResponses.MistbornWork];
        Assert.Equal(new[] { "Adventure", "high fantasy" }, mistborn.Genres);
        Assert.Equal(new[] { "Fiction", "Adventure", "Magic", "Thieves", "Fantasía" }, mistborn.Subjects);

        OpenLibraryWork threeBody = works[OpenLibraryResponses.ThreeBodyWork];
        Assert.Equal(new[] { "Sci-Fi", "Fantasy" }, threeBody.Genres);
        Assert.Equal(new[]
        {
            "Hugo Award Winner", "Human-alien encounters", "Fiction", "Science fiction",
            "Cultural Revolution (China : 1966-1976) fast (OCoLC)fst01352662", "Fantasy",
        }, threeBody.Subjects);
    }

    [Fact]
    public void WorkSearch_GenrePrefixedSubjectsAreGenres_OtherFacetsDropped()
    {
        OpenLibraryWork onePiece = OpenLibraryParser.ParseWorkSearch(OpenLibraryResponses.WorkSearch)["/works/OL8215661W"];

        Assert.Equal(new[] { "adventure", "comedy drama", "science fantasy" }, onePiece.Genres);
        Assert.Equal(new[] { "Pirates", "Treasure troves" }, onePiece.Subjects);
    }

    [Fact]
    public void WorkSearch_DuplicatesIgnoringCase_AreDropped()
    {
        OpenLibraryWork work = OpenLibraryParser.ParseWorkSearch(
            """{"docs":[{"key":"/works/OL1W","genre_name":["Fantasy","fantasy"],"subject":["Magic","magic "," ","genre:Fantasy"]}]}""")["/works/OL1W"];

        Assert.Equal(new[] { "Fantasy" }, work.Genres);
        Assert.Equal(new[] { "Magic" }, work.Subjects);
    }

    [Fact]
    public void WorkDescription_ObjectForm_TidiesLineEndings()
    {
        string description = OpenLibraryParser.ParseWorkDescription(OpenLibraryResponses.ThreeBodyWorkRecord);

        Assert.Equal("Cixin Liu's trilogy-opening novel about first contact with aliens.\n\n"
            + "Set against the backdrop of China's Cultural Revolution, a secret military project sends signals into space.", description);
    }

    [Fact]
    public void WorkDescription_StringForm_IsTrimmed()
    {
        string description = OpenLibraryParser.ParseWorkDescription(OpenLibraryResponses.OnePieceWorkRecord);

        Assert.StartsWith("When Monkey D. Luffy", description);
        Assert.EndsWith("\"One Piece.\"", description);
    }

    [Theory]
    [InlineData("""{"key":"/works/OL1W"}""")]
    [InlineData("""{"description":"   "}""")]
    [InlineData("""{"description":{"type":"/type/text"}}""")]
    [InlineData("""{"description":42}""")]
    public void WorkDescription_MissingOrEmpty_IsNull(string json)
    {
        Assert.Null(OpenLibraryParser.ParseWorkDescription(json));
    }

    [Fact]
    public void MalformedJson_Throws()
    {
        Assert.ThrowsAny<JsonException>(() => OpenLibraryParser.ParseBooksDetails("<!DOCTYPE html>"));
        Assert.ThrowsAny<JsonException>(() => OpenLibraryParser.ParseWorkSearch("{\"docs\":["));
    }

    [Theory]
    [InlineData("August 31st 2010", 2010)]
    [InlineData("June 2003", 2003)]
    [InlineData("2006", 2006)]
    [InlineData("2014-11-11", 2014)]
    [InlineData("20 Luglio 2026", 2026)]
    [InlineData("c1985.", 1985)]
    [InlineData("12345", null)]
    [InlineData("n.d.", null)]
    [InlineData(null, null)]
    public void ParseYear_FreeTextDates(string date, int? expected)
    {
        Assert.Equal(expected, OpenLibraryParser.ParseYear(date));
    }

    [Fact]
    public void BooksDetails_ReadIdentifyFields()
    {
        OpenLibraryEdition threeBody = OpenLibraryParser.ParseBooksDetails(OpenLibraryResponses.BooksDetails)[OpenLibraryResponses.ThreeBodyIsbn];

        Assert.Equal("The Three-Body Problem", threeBody.Title);
        Assert.Equal("Remembrance of Earth's Past, Book 1", threeBody.Series);
        Assert.Equal(("Ken Liu", "Translator"), Assert.Single(threeBody.Contributors));
    }

    [Fact]
    public void BooksDetails_ByEditionKey_IsKeyedByTheId()
    {
        Dictionary<string, OpenLibraryEdition> editions = OpenLibraryParser.ParseBooksDetails(OpenLibraryResponses.RecordByKey);

        OpenLibraryEdition mistborn = editions["OL3418158M"];
        Assert.Equal("Mistborn|The Final Empire", $"{mistborn.Title}|{mistborn.Subtitle}");
        Assert.Equal(new[] { "076531178X" }, mistborn.Isbns);
    }

    [Fact]
    public void WorkSearch_ReadsAuthors()
    {
        OpenLibraryWork work = OpenLibraryParser.ParseWorkSearch(
            """{"docs":[{"key":"/works/OL1W","author_name":["刘慈欣","刘慈欣"]}]}""")["/works/OL1W"];

        Assert.Equal(new[] { "刘慈欣" }, work.Authors);
    }

    [Fact]
    public void Candidates_AreWorksWithTheirBestEdition_InOrder()
    {
        List<OpenLibraryCandidate> candidates = OpenLibraryParser.ParseCandidates(OpenLibraryResponses.CandidateSearch);

        Assert.Equal(2, candidates.Count);   // the work with no edition is skipped
        OpenLibraryCandidate first = candidates[0];
        Assert.Equal("/books/OL24383834M", first.EditionKey);
        Assert.Equal("The Way of Kings", first.Title);
        Assert.Null(first.Subtitle);
        Assert.Equal(new[] { "Brandon Sanderson" }, first.Authors);
        Assert.Equal(2010, first.PublishYear);
        Assert.Equal("Tor", first.Publisher);
        Assert.Equal(8890435, first.CoverId);
        Assert.Equal(new[] { "0765326353", "9780765326355" }, first.Isbns);
        Assert.Equal("Way of Kings Part One", candidates[1].Title);
    }

    [Theory]
    [InlineData("Translator", "trl")]
    [InlineData("Translated by", "trl")]
    [InlineData("Illustrator", "ill")]
    [InlineData("Illustrations", "ill")]
    [InlineData("Cover Art", "cov")]
    [InlineData("Lettering", "ltr")]
    [InlineData("Senior Editor", "edt")]
    [InlineData("Colorist", "clr")]
    [InlineData("Artist", "art")]
    [InlineData("Narrator", "ctb")]
    [InlineData(null, "ctb")]
    [InlineData("Author name as appears on this edition", null)]
    [InlineData("Co-author", null)]
    public void MapRole(string role, string expected)
    {
        Assert.Equal(expected, OpenLibraryParser.MapRole(role));
    }

    [Theory]
    [InlineData("The Mistborn Saga #1", "The Mistborn Saga", 1.0)]
    [InlineData("Remembrance of Earth's Past, Book 1", "Remembrance of Earth's Past", 1.0)]
    [InlineData("ONE PIECE (English) (1)", "ONE PIECE (English)", 1.0)]
    [InlineData("Discworld ; 3", "Discworld", 3.0)]
    [InlineData("The Expanse, Vol. 2.5", "The Expanse", 2.5)]
    [InlineData("Dune Chronicles no. 4", "Dune Chronicles", 4.0)]
    [InlineData("Facebook 3", "Facebook 3", null)]
    [InlineData("Cosmere", "Cosmere", null)]
    [InlineData("  ", null, null)]
    [InlineData(null, null, null)]
    public void ParseSeries_BestGuess(string series, string name, double? position)
    {
        Assert.Equal((name, position), OpenLibraryParser.ParseSeries(series));
    }

    [Fact]
    public void CoverIds_KeepEveryCover_SkippingDeletedOnes()
    {
        OpenLibraryEdition threeBody = OpenLibraryParser.ParseBooksDetails(OpenLibraryResponses.BooksDetails)[OpenLibraryResponses.ThreeBodyIsbn];

        Assert.Equal(new long[] { 9157544, 9094212 }, threeBody.CoverIds);
        Assert.Equal(new long[] { 14658316, 1 }, OpenLibraryParser.ParseWorkCovers("""{"covers":[14658316,-1,1,14658316]}"""));
        Assert.Empty(OpenLibraryParser.ParseWorkCovers("""{"key":"/works/OL1W"}"""));
    }
}

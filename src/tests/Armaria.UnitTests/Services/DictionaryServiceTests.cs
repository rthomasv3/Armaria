using System.Collections.Generic;
using System.IO;
using System.Linq;
using Armaria.Server;
using Armaria.Server.DataAccess;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Xunit;

namespace Armaria.UnitTests.Services;

// The lookup over the real WordNet database that ships with the server: which headwords a
// selection finds, in what order, and how glosses split into definitions and examples.
public sealed class DictionaryServiceTests
{
    private readonly DictionaryService _service = new DictionaryService(new DictionaryRepository(new ServerConfig()));

    [Fact]
    public void TheDatabase_ShipsBesideTheBinary()
    {
        Assert.True(File.Exists(new ServerConfig().DictionaryPath));
    }

    [Fact]
    public void AWord_GivesItsSenses_MostCommonFirst()
    {
        DictionaryResult result = _service.Lookup("possession");

        Assert.Equal(DictionaryStatus.Success, result.Status);
        DictionaryEntry entry = Assert.Single(result.Entries);
        Assert.Equal("possession", entry.Headword);
        DictionaryGroup noun = Assert.Single(entry.Groups);
        Assert.Equal("noun", noun.PartOfSpeech);
        Assert.Equal(7, noun.Senses.Count);
        Assert.Equal("the act of having and controlling property", noun.Senses[0].Definition);
        Assert.Equal(new[] { "they took possession of the ball on their own goal line" }, noun.Senses[6].Examples);
    }

    [Theory]
    [InlineData("acknowledged", new[] { "acknowledged", "acknowledge" })]
    [InlineData("saw", new[] { "saw", "see" })]
    [InlineData("leaves", new[] { "leaf", "leave" })]
    [InlineData("views", new[] { "view" })]
    [InlineData("ran", new[] { "run" })]
    [InlineData("running", new[] { "running", "run" })]
    [InlineData("stopped", new[] { "stopped", "stop" })]
    [InlineData("bigger", new[] { "bigger", "big" })]
    [InlineData("happier", new[] { "happy" })]
    [InlineData("united", new[] { "united", "unite" })]
    public void Headwords_TheWordFirst_ThenItsBaseForms(string word, string[] headwords)
    {
        Assert.Equal(headwords, _service.Lookup(word).Entries.Select(e => e.Headword));
    }

    [Fact]
    public void Groups_FollowTheirMostCommonSense()
    {
        List<DictionaryGroup> groups = _service.Lookup("views").Entries[0].Groups;

        Assert.Equal(new[] { "noun", "verb" }, groups.Select(g => g.PartOfSpeech));
        Assert.Equal(10, groups[0].Senses.Count);
    }

    [Fact]
    public void Phrases_AreLookedUp_WithSpaces()
    {
        DictionaryEntry entry = Assert.Single(_service.Lookup("human  race").Entries);

        Assert.Equal("human race", entry.Headword);
    }

    [Theory]
    [InlineData("“Possession,”", "Possession")]
    [InlineData("Bingley’s", "Bingley")]
    [InlineData("  fall of\nnight. ", "fall of night")]
    [InlineData("well-known", "well-known")]
    public void TheSelection_IsCleaned(string text, string word)
    {
        Assert.Equal(word, DictionaryService.Clean(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("…")]
    [InlineData("one two three four")]
    public void NotAWord_IsInvalid(string text)
    {
        Assert.Equal(DictionaryStatus.InvalidWord, _service.Lookup(text).Status);
    }

    [Fact]
    public void AnUnknownWord_FindsNothing()
    {
        DictionaryResult result = _service.Lookup("Netherfield");

        Assert.Equal(DictionaryStatus.Success, result.Status);
        Assert.Empty(result.Entries);
    }

    [Fact]
    public void AMissingDatabase_IsUnavailable()
    {
        DictionaryService service = new DictionaryService(new DictionaryRepository(new ServerConfig { DictionaryPath = "/nowhere/wordnet.sqlite" }));

        Assert.Equal(DictionaryStatus.Unavailable, service.Lookup("possession").Status);
    }

    [Fact]
    public void Glosses_SplitIntoTheDefinitionAndExamples()
    {
        DictionarySense sense = DictionaryService.Split("softly bright or radiant; \"a house aglow with lights\"; \"glowing embers\"");

        Assert.Equal("softly bright or radiant", sense.Definition);
        Assert.Equal(new[] { "a house aglow with lights", "glowing embers" }, sense.Examples);
    }

    [Fact]
    public void Examples_KeepTheirSemicolons_AndAttributions()
    {
        DictionarySense sense = DictionaryService.Split(
            "a victory; \"the harder the conflict; the more glorious the triumph\"--Thomas Paine; \"won't\"");

        Assert.Equal("a victory", sense.Definition);
        Assert.Equal(new[] { "the harder the conflict; the more glorious the triumph — Thomas Paine", "won’t" }, sense.Examples);
    }

    [Fact]
    public void RemarksInBrackets_JoinTheDefinition_WithCurlyQuotes()
    {
        DictionarySense sense = DictionaryService.Split("at or in or to any place; \"you can find this food anywhere\"; (`anyplace' is used informally for `anywhere')");

        Assert.Equal("at or in or to any place (‘anyplace’ is used informally for ‘anywhere’)", sense.Definition);
        Assert.Equal(new[] { "you can find this food anywhere" }, sense.Examples);
    }

    [Fact]
    public void QuotedWords_InADefinition_GetCurlyQuotes()
    {
        Assert.Equal("purpose; the phrase ‘with a view to’ means ‘with the intention of’",
            DictionaryService.Curly("purpose; the phrase `with a view to' means `with the intention of'"));
    }
}

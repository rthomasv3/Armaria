using Armaria.Server.Services.Search;
using Xunit;

namespace Armaria.UnitTests.Services;

// The folding rules, on the generated
// table. The server runs in invariant mode, as these tests do not need to: none of this
// may depend on culture data.
public sealed class TextFoldingTests
{
    [Theory]
    [InlineData("Pokémon", "pokemon")]
    [InlineData("Brontë", "bronte")]
    [InlineData("García Márquez", "garcia marquez")]
    [InlineData("Dvořák", "dvorak")]
    [InlineData("Tōkyō Ghoul", "tokyo ghoul")]
    [InlineData("Nguyễn", "nguyen")]
    [InlineData("Ὀδύσσεια", "οδυσσεια")]
    [InlineData("ОДИССЕЯ", "одиссея")]
    public void Accents_AndCase_Fold(string text, string folded)
    {
        Assert.Equal(folded, TextFolding.Fold(text));
    }

    [Theory]
    [InlineData("Łódź", "lodz")]
    [InlineData("Søren", "soren")]
    [InlineData("Æsop", "aesop")]
    [InlineData("Œuvres", "oeuvres")]
    [InlineData("Straße", "strasse")]
    [InlineData("Þórbergur", "thorbergur")]
    [InlineData("İstanbul ılık", "istanbul ilik")]
    public void LettersUnicodeDoesNotSplit_FoldByHand(string text, string folded)
    {
        Assert.Equal(folded, TextFolding.Fold(text));
    }

    [Theory]
    [InlineData("ＯＮＥ　ＰＩＥＣＥ １巻", "one piece 1巻")]
    [InlineData("ﬁnal", "final")]
    [InlineData("Philosopher’s Stone", "philosopher's stone")]
    [InlineData("“Quoted”", "\"quoted\"")]
    [InlineData("1914–1918 — war", "1914-1918 - war")]
    public void CompatibilityForms_AndPunctuation_Fold(string text, string folded)
    {
        Assert.Equal(folded, TextFolding.Fold(text));
    }

    [Fact]
    public void JapaneseVoicingMarks_AreKept_AndHalfWidthKatakanaMatchesFullWidth()
    {
        Assert.NotEqual(TextFolding.Fold("カ"), TextFolding.Fold("ガ"));
        Assert.Equal(TextFolding.Fold("ガンダム"), TextFolding.Fold("ｶﾞﾝﾀﾞﾑ"));
        Assert.Equal("進撃の巨人", TextFolding.Fold("進撃の巨人"));
    }

    [Fact]
    public void Hangul_StaysComposed()
    {
        Assert.Equal("나 혼자만 레벨업", TextFolding.Fold("나 혼자만 레벨업"));
    }

    [Fact]
    public void FinalSigma_MatchesSigma()
    {
        Assert.Equal("οδυσσευσ", TextFolding.Fold("Οδυσσευς"));
    }

    [Fact]
    public void PlainLowercaseAscii_ComesBackAsItIs()
    {
        string text = "the final empire";

        Assert.Same(text, TextFolding.Fold(text));
        Assert.Equal("the final empire", TextFolding.Fold("The Final EMPIRE"));
        Assert.Equal("", TextFolding.Fold(null));
    }

    [Fact]
    public void ADecomposedAccent_FoldsLikeAComposedOne()
    {
        Assert.Equal(TextFolding.Fold("Pokémon"), TextFolding.Fold("Pokémon"));
    }
}

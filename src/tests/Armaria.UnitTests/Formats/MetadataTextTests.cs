using Armaria.Server.Formats;
using Xunit;

namespace Armaria.UnitTests.Formats;

public sealed class MetadataTextTests
{
    [Theory]
    [InlineData("9780007322558", "9780007322558")]
    [InlineData("978-1-938570-34-6", "9781938570346")]
    [InlineData("urn:isbn:9780441791590", "9780441791590")]
    [InlineData("ISBN 0-441-79159-X", "044179159X")]
    [InlineData("9780007322559", null)]          // bad checksum
    [InlineData("calibre:64", null)]
    [InlineData("3359359", null)]
    [InlineData("1234567890123", null)]          // valid-looking length, wrong prefix/checksum
    [InlineData("0000000000", null)]             // placeholders that pass the checksum
    [InlineData("9780000000002", null)]
    [InlineData("1111111111", null)]
    [InlineData("9791111111111", null)]
    [InlineData("0000000019", "0000000019")]     // a real-shaped ISBN with leading zeros
    [InlineData(null, null)]
    public void NormalizeIsbn(string input, string expected)
    {
        Assert.Equal(expected, MetadataText.NormalizeIsbn(input));
    }

    [Theory]
    [InlineData("<div><p>One &amp; two.</p><p>Three</p></div>", "One & two.\n\nThree")]
    [InlineData("Plain text", "Plain text")]
    [InlineData("<p>  spaced\n  out  </p>", "spaced out")]
    [InlineData("<p></p>", null)]
    [InlineData(null, null)]
    public void HtmlToText(string html, string expected)
    {
        Assert.Equal(expected, MetadataText.HtmlToText(html));
    }

    [Theory]
    [InlineData("1966-01-02T00:00:00+00:00", 1966)]
    [InlineData("2010", 2010)]
    [InlineData("0101-01-01T00:00:00+00:00", null)]   // Calibre's "no date"
    [InlineData("unknown", null)]
    public void ParseYear(string date, int? expected)
    {
        Assert.Equal(expected, MetadataText.ParseYear(date));
    }

    [Theory]
    [InlineData("3.0", 3.0)]
    [InlineData("2.5", 2.5)]
    [InlineData("0", 0.0)]
    [InlineData("-1", null)]
    [InlineData("x", null)]
    public void ParsePosition(string input, double? expected)
    {
        Assert.Equal(expected, MetadataText.ParsePosition(input));
    }
}

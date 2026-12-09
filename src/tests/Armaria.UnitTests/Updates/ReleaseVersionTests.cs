using Armaria.Server.Updates;
using Xunit;

namespace Armaria.UnitTests.Updates;

public sealed class ReleaseVersionTests
{
    [Theory]
    [InlineData("1.2.3", "1.2.3", false)]
    [InlineData("v1.2.3", "1.2.3", false)]
    [InlineData(" 1.0.0-rc.1 ", "1.0.0-rc.1", true)]
    [InlineData("1.0.0-rc.1+c8c425d", "1.0.0-rc.1", true)]
    [InlineData("1.0.0+c8c425d-dirty", "1.0.0", false)]
    [InlineData("10.20.30-alpha-1.x", "10.20.30-alpha-1.x", true)]
    public void Parse_ReadsVersions(string text, string expected, bool preRelease)
    {
        ReleaseVersion version = ReleaseVersion.Parse(text);

        Assert.Equal(expected, version.ToString());
        Assert.Equal(preRelease, version.IsPreRelease);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("1.2.x")]
    [InlineData("-1.2.3")]
    [InlineData("1.2.3-")]
    [InlineData("1.2.3-rc..1")]
    [InlineData("1.2.3-rc_1")]
    [InlineData("latest")]
    public void Parse_RefusesWhatIsntAVersion(string text)
    {
        Assert.Null(ReleaseVersion.Parse(text));
    }

    // Each is older than the one after it.
    [Theory]
    [InlineData("0.9.9", "1.0.0")]
    [InlineData("1.0.0", "1.0.1")]
    [InlineData("1.0.9", "1.1.0")]
    [InlineData("1.9.0", "1.10.0")]
    [InlineData("1.9.9", "2.0.0")]
    [InlineData("1.0.0-rc.1", "1.0.0")]
    [InlineData("1.0.0-rc.1", "1.0.0-rc.2")]
    [InlineData("1.0.0-rc.2", "1.0.0-rc.10")]
    [InlineData("1.0.0-alpha", "1.0.0-beta")]
    [InlineData("1.0.0-rc", "1.0.0-rc.1")]
    [InlineData("1.0.0-1", "1.0.0-rc")]
    [InlineData("1.0.0", "1.1.0-rc.1")]
    public void Compare_OrdersVersions(string older, string newer)
    {
        Assert.True(ReleaseVersion.Parse(older).CompareTo(ReleaseVersion.Parse(newer)) < 0);
        Assert.True(ReleaseVersion.Parse(newer).CompareTo(ReleaseVersion.Parse(older)) > 0);
    }

    [Theory]
    [InlineData("1.0.0", "v1.0.0")]
    [InlineData("1.0.0-rc.1", "1.0.0-rc.1+c8c425d")]
    [InlineData("1.0.0+a", "1.0.0+b")]
    public void Compare_IgnoresTheTagPrefixAndTheBuild(string left, string right)
    {
        Assert.Equal(0, ReleaseVersion.Parse(left).CompareTo(ReleaseVersion.Parse(right)));
    }

    [Fact]
    public void Compare_AnythingIsNewerThanNothing()
    {
        Assert.True(ReleaseVersion.Parse("0.0.1").CompareTo(null) > 0);
    }
}

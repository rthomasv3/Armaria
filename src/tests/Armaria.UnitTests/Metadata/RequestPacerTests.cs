using System;
using Armaria.Server.Metadata;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Metadata;

public sealed class RequestPacerTests
{
    [Fact]
    public void Reserve_SpacesCallersOneIntervalApart()
    {
        FakeTimeProvider time = new FakeTimeProvider();
        RequestPacer pacer = new RequestPacer(TimeSpan.FromSeconds(1), time);

        Assert.Equal(TimeSpan.Zero, pacer.Reserve());
        Assert.Equal(TimeSpan.FromSeconds(1), pacer.Reserve());
        Assert.Equal(TimeSpan.FromSeconds(2), pacer.Reserve());
    }

    [Fact]
    public void Reserve_AfterAQuietSpell_IsImmediate()
    {
        FakeTimeProvider time = new FakeTimeProvider();
        RequestPacer pacer = new RequestPacer(TimeSpan.FromSeconds(1), time);
        pacer.Reserve();

        time.Advance(TimeSpan.FromMilliseconds(400));
        Assert.Equal(TimeSpan.FromMilliseconds(600), pacer.Reserve());

        time.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(TimeSpan.Zero, pacer.Reserve());
    }

    [Theory]
    [InlineData(null, 1000)]
    [InlineData("admin@example.org", 334)]
    public void OpenLibraryInterval_FollowsTheDocumentedLimits(string email, int milliseconds)
    {
        Assert.Equal(TimeSpan.FromMilliseconds(milliseconds), RequestPacer.OpenLibraryInterval(email));
    }
}

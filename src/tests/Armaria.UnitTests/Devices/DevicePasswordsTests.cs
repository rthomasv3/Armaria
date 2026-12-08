using System.Collections.Generic;
using Armaria.Server.Devices;
using Xunit;

namespace Armaria.UnitTests.Devices;

public sealed class DevicePasswordsTests
{
    [Fact]
    public void TheWordList_IsTheEffList_WithoutItsHyphenatedWords()
    {
        Assert.Equal(7772, DevicePasswords.ListLength);
    }

    [Fact]
    public void Generate_IsFourLowercaseWords_SeparatedBySpaces_AndDiffersEachTime()
    {
        HashSet<string> seen = new HashSet<string>();
        for (int i = 0; i < 50; i++)
        {
            string password = DevicePasswords.Generate();
            Assert.Matches("^[a-z]+ [a-z]+ [a-z]+ [a-z]+$", password);
            seen.Add(password);
        }
        Assert.Equal(50, seen.Count);
    }

    [Fact]
    public void Key_IsKOReadersMd5OfThePassword()
    {
        // KOReader sends md5(password) as lowercase hex.
        Assert.Equal("a939e7a0e6fffde65b1d5ab229af0e90", DevicePasswords.Key("maple orbit crisp lunar"));
    }
}

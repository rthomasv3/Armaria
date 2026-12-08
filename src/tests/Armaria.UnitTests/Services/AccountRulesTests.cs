using Armaria.Server.Services;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class AccountRulesTests
{
    [Fact]
    public void NormalizeUsername_TrimsAndBoundsLength()
    {
        Assert.Equal("Robert", AccountRules.NormalizeUsername("  Robert  "));
        Assert.Equal(new string('a', 64), AccountRules.NormalizeUsername(new string('a', 64)));
        Assert.Null(AccountRules.NormalizeUsername(new string('a', 65)));
        Assert.Null(AccountRules.NormalizeUsername("bad\nname"));
    }

    [Fact]
    public void IsValidPassword_EightToMaxCharacters()
    {
        Assert.False(AccountRules.IsValidPassword("1234567"));
        Assert.True(AccountRules.IsValidPassword("12345678"));
        Assert.True(AccountRules.IsValidPassword(" spaces count "));
        Assert.False(AccountRules.IsValidPassword(new string('a', AccountRules.MaxPasswordLength + 1)));
    }

    [Fact]
    public void IsValidInstallId_AllowsIdCharactersOnly()
    {
        Assert.True(AccountRules.IsValidInstallId("0f3a9c_B-7"));
        Assert.False(AccountRules.IsValidInstallId(new string('a', AccountRules.MaxInstallIdLength + 1)));
        Assert.False(AccountRules.IsValidInstallId("é"));
    }

    [Fact]
    public void NormalizeDeviceName_DefaultsAndShortens()
    {
        Assert.Equal("Phone", AccountRules.NormalizeDeviceName(" Phone "));
        Assert.Equal(AccountRules.DefaultDeviceName, AccountRules.NormalizeDeviceName(null));
        Assert.Equal(AccountRules.DefaultDeviceName, AccountRules.NormalizeDeviceName("bad\u0007name"));
        Assert.Equal(AccountRules.MaxDeviceNameLength, AccountRules.NormalizeDeviceName(new string('x', 100)).Length);
    }
}

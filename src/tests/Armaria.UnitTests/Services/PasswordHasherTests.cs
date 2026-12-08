using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Xunit;

namespace Armaria.UnitTests.Services;

// Low iteration counts keep these fast; the format and logic don't depend on the count.
public sealed class PasswordHasherTests
{
    [Fact]
    public void Hash_IsPhcString()
    {
        string hash = new PasswordHasher(1000).Hash("correct horse");

        string[] parts = hash.Split('$');
        Assert.Equal(5, parts.Length);
        Assert.Equal("pbkdf2-sha256", parts[1]);
        Assert.Equal("i=1000", parts[2]);
        Assert.DoesNotContain("=", parts[3]);
        Assert.DoesNotContain("=", parts[4]);
    }

    [Fact]
    public void Hash_SaltsEachHash()
    {
        PasswordHasher hasher = new PasswordHasher(1000);

        Assert.NotEqual(hasher.Hash("same"), hasher.Hash("same"));
    }

    [Fact]
    public void Verify_CorrectPassword_Succeeds()
    {
        PasswordHasher hasher = new PasswordHasher(1000);

        Assert.Equal(PasswordVerification.Success, hasher.Verify("correct horse", hasher.Hash("correct horse")));
    }

    [Fact]
    public void Verify_WrongPassword_Fails()
    {
        PasswordHasher hasher = new PasswordHasher(1000);

        Assert.Equal(PasswordVerification.Failed, hasher.Verify("wrong horse", hasher.Hash("correct horse")));
    }

    [Fact]
    public void Verify_OlderIterationCount_AsksForRehash()
    {
        string oldHash = new PasswordHasher(1000).Hash("pw");

        Assert.Equal(PasswordVerification.SuccessRehashNeeded, new PasswordHasher(2000).Verify("pw", oldHash));
        Assert.Equal(PasswordVerification.Failed, new PasswordHasher(2000).Verify("nope", oldHash));
    }

    [Fact]
    public void Verify_KnownVector_MatchesPbkdf2Sha256()
    {
        // PBKDF2-HMAC-SHA256("password", salt "salt", 1 iteration, 32 bytes), computed
        // independently with Python's hashlib.pbkdf2_hmac - so the stored format interoperates.
        string stored = "$pbkdf2-sha256$i=1$c2FsdA$Eg+2z/z4syxD5yJSVsT4N6hlSMkszDVICAWYfLcL4Xs";

        Assert.Equal(PasswordVerification.Success, new PasswordHasher(1).Verify("password", stored));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("plaintext")]
    [InlineData("$argon2id$v=19$m=65536,t=3,p=4$c2FsdA$aGFzaA")]
    [InlineData("$pbkdf2-sha256$i=abc$c2FsdA$aGFzaA")]
    [InlineData("$pbkdf2-sha256$i=0$c2FsdA$aGFzaA")]
    [InlineData("$pbkdf2-sha256$i=1000$not*base64$aGFzaA")]
    [InlineData("$pbkdf2-sha256$i=1000$c2FsdA$aGFzaA")]
    public void Verify_MalformedStoredHash_FailsWithoutThrowing(string stored)
    {
        Assert.Equal(PasswordVerification.Failed, new PasswordHasher(1000).Verify("pw", stored));
    }

    [Fact]
    public void DefaultIterations_IsOwaspRecommendation()
    {
        Assert.Equal(600_000, PasswordHasher.DefaultIterations);
    }
}

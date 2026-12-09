using System.Text.RegularExpressions;
using Armaria.Server;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Logging;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Armaria.UnitTests.Fakes;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class SetupServiceTests
{
    private readonly FakeUserRepository _users = new FakeUserRepository();
    private readonly FakePasswordHasher _hasher = new FakePasswordHasher();
    private readonly FakeSessionService _sessions = new FakeSessionService { NextSignIn = SessionFixtures.SignedIn() };

    [Fact]
    public void IsSetupRequired_UntilAnAdminExists()
    {
        SetupService service = Create("ABCD-EFGH");
        Assert.True(service.IsSetupRequired());

        _users.Add(new UserData { Username = "a", PasswordHash = "h", Role = UserRole.Admin });

        Assert.False(service.IsSetupRequired());
    }

    [Fact]
    public void CompleteSetup_ValidInput_CreatesAdminAndSignsIn()
    {
        SetupService service = Create("ABCD-EFGH");

        SetupResult result = service.CompleteSetup("ABCD-EFGH", "  Robert ", "password1", "install-1", "Phone");

        Assert.Equal(SetupStatus.Success, result.Status);
        UserData admin = Assert.Single(_users.Users);
        Assert.Equal("Robert", admin.Username);
        Assert.Equal(UserRole.Admin, admin.Role);
        Assert.Equal("fake$2$password1", admin.PasswordHash);
        Assert.Equal("Robert", _sessions.LastUsername);
        Assert.Equal("install-1", _sessions.LastInstallId);
        Assert.Same(_sessions.NextSignIn, result.SignIn);
        Assert.False(service.IsSetupRequired());
    }

    [Theory]
    [InlineData("abcd-efgh")]
    [InlineData("ABCDEFGH")]
    [InlineData(" abcd efgh ")]
    public void CompleteSetup_CodeIgnoresCaseSpacesAndDashes(string entered)
    {
        Assert.Equal(SetupStatus.Success, Create("ABCD-EFGH").CompleteSetup(entered, "a", "password1", "i", null).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ABCD-EFGX")]
    [InlineData("ABCD")]
    public void CompleteSetup_WrongCode_IsRejected(string entered)
    {
        SetupResult result = Create("ABCD-EFGH").CompleteSetup(entered, "a", "password1", "i", null);

        Assert.Equal(SetupStatus.InvalidSetupCode, result.Status);
        Assert.Empty(_users.Users);
    }

    [Fact]
    public void CompleteSetup_AdminExists_IsAlreadyComplete_EvenWithTheRightCode()
    {
        SetupService service = Create("ABCD-EFGH");
        service.CompleteSetup("ABCD-EFGH", "first", "password1", "i", null);

        SetupResult result = service.CompleteSetup("ABCD-EFGH", "second", "password1", "i", null);

        Assert.Equal(SetupStatus.AlreadyComplete, result.Status);
        Assert.Single(_users.Users);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("tab\tname")]
    public void CompleteSetup_InvalidUsername_IsRejected(string username)
    {
        Assert.Equal(SetupStatus.InvalidUsername, Create("C").CompleteSetup("C", username, "password1", "i", null).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    [InlineData("1234567")]
    public void CompleteSetup_InvalidPassword_IsRejected(string password)
    {
        Assert.Equal(SetupStatus.InvalidPassword, Create("C").CompleteSetup("C", "a", password, "i", null).Status);
        Assert.Empty(_users.Users);
    }

    [Fact]
    public void CompleteSetup_InvalidInstallId_RejectedBeforeCreatingAdmin()
    {
        Assert.Equal(SetupStatus.InvalidInstallId, Create("C").CompleteSetup("C", "a", "password1", "bad id", null).Status);
        Assert.Empty(_users.Users);
    }

    [Fact]
    public void NoConfiguredCode_GeneratesOneAndLogsIt()
    {
        FakeLogService logger = new FakeLogService();
        SetupService service = new SetupService(new ServerConfig(), _users, _hasher, _sessions, logger);

        service.AnnounceIfRequired();

        Match match = Regex.Match(logger.LastMessage, "[A-Z0-9]{4}-[A-Z0-9]{4}-[A-Z0-9]{4}");
        Assert.True(match.Success, logger.LastMessage);
        Assert.DoesNotMatch("[01OIL]", match.Value);
        Assert.Equal(SetupStatus.Success, service.CompleteSetup(match.Value, "a", "password1", "i", null).Status);
    }

    [Fact]
    public void TheSetupMessage_IsLoggedWhateverTheLogLevel()
    {
        FakeLogService logger = new FakeLogService { Minimum = LogSeverity.Error };
        SetupService service = new SetupService(new ServerConfig(), _users, _hasher, _sessions, logger);

        service.AnnounceIfRequired();

        (LogSeverity severity, string message, _) = Assert.Single(logger.Entries);
        Assert.Equal(LogSeverity.Setup, severity);
        Assert.StartsWith("Open Armaria in a browser and enter setup code ", message);
    }

    [Fact]
    public void ConfiguredCode_IsNotWrittenToTheLog()
    {
        FakeLogService logger = new FakeLogService();
        SetupService service = new SetupService(new ServerConfig { SetupCode = "SECRET-CODE" }, _users, _hasher, _sessions, logger);

        service.AnnounceIfRequired();

        Assert.Contains("ARMARIA_SETUP_CODE", logger.LastMessage);
        Assert.DoesNotContain("SECRET", logger.LastMessage);
    }

    [Fact]
    public void AnnounceIfRequired_AfterSetup_LogsNothing()
    {
        FakeLogService logger = new FakeLogService();
        _users.Add(new UserData { Username = "a", PasswordHash = "h", Role = UserRole.Admin });

        new SetupService(new ServerConfig(), _users, _hasher, _sessions, logger).AnnounceIfRequired();

        Assert.Null(logger.LastMessage);
    }

    private SetupService Create(string code)
    {
        return new SetupService(new ServerConfig { SetupCode = code }, _users, _hasher, _sessions, new FakeLogService());
    }
}

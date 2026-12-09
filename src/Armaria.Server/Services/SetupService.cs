using System.Security.Cryptography;
using System.Text;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Logging;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

// The setup code closes the window where someone else could claim an internet-exposed
// server first. It comes from ARMARIA_SETUP_CODE, or is generated per process start and
// logged, as a [setup] line that every log level shows. Once an admin exists, setup is
// closed and the code is ignored.
public sealed class SetupService : ISetupService
{
    // No 0/O, 1/I/L: easy to read out of a log and type.
    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int CodeLength = 12;

    private readonly IUserRepository _users;
    private readonly IPasswordHasher _hasher;
    private readonly ISessionService _sessions;
    private readonly ILogService _log;
    private readonly string _setupCode;
    private readonly bool _codeFromEnvironment;
    // Setup never reopens, so once complete there's no need to ask the database again.
    private volatile bool _complete;

    public SetupService(ServerConfig config, IUserRepository users, IPasswordHasher hasher, ISessionService sessions,
        ILogService log)
    {
        _users = users;
        _hasher = hasher;
        _sessions = sessions;
        _log = log;
        _codeFromEnvironment = !string.IsNullOrWhiteSpace(config.SetupCode);
        _setupCode = _codeFromEnvironment ? config.SetupCode.Trim() : GenerateCode();
    }

    public bool IsSetupRequired()
    {
        if (!_complete && _users.AnyAdmin())
        {
            _complete = true;
        }
        return !_complete;
    }

    public void AnnounceIfRequired()
    {
        if (IsSetupRequired())
        {
            if (_codeFromEnvironment)
            {
                _log.Write(LogSeverity.Setup, "Open Armaria in a browser and enter the setup code from ARMARIA_SETUP_CODE.");
            }
            else
            {
                _log.Write(LogSeverity.Setup, $"Open Armaria in a browser and enter setup code {_setupCode}");
            }
        }
    }

    public SetupResult CompleteSetup(string setupCode, string username, string password, string installId, string deviceName)
    {
        SetupResult result;
        string normalizedUsername = AccountRules.NormalizeUsername(username);
        if (!IsSetupRequired())
        {
            result = new SetupResult { Status = SetupStatus.AlreadyComplete };
        }
        else if (!CodeMatches(setupCode))
        {
            result = new SetupResult { Status = SetupStatus.InvalidSetupCode };
        }
        else if (normalizedUsername == null)
        {
            result = new SetupResult { Status = SetupStatus.InvalidUsername };
        }
        else if (!AccountRules.IsValidPassword(password))
        {
            result = new SetupResult { Status = SetupStatus.InvalidPassword };
        }
        else if (!AccountRules.IsValidInstallId(installId))
        {
            result = new SetupResult { Status = SetupStatus.InvalidInstallId };
        }
        else
        {
            UserData admin = new UserData
            {
                Username = normalizedUsername,
                PasswordHash = _hasher.Hash(password),
                Role = UserRole.Admin,
            };
            if (_users.AddFirstAdmin(admin) == 0)
            {
                // Another setup request won the race.
                _complete = true;
                result = new SetupResult { Status = SetupStatus.AlreadyComplete };
            }
            else
            {
                _complete = true;
                _log.Info($"Setup complete: created admin {admin.Username}");
                result = new SetupResult
                {
                    Status = SetupStatus.Success,
                    SignIn = _sessions.StartSession(admin, installId, deviceName),
                };
            }
        }
        return result;
    }

    // Ignores case, spaces and dashes, so "abcd efgh" matches ABCD-EFGH.
    private bool CodeMatches(string candidate)
    {
        byte[] expected = Encoding.UTF8.GetBytes(Normalize(_setupCode));
        byte[] actual = Encoding.UTF8.GetBytes(Normalize(candidate ?? ""));
        return actual.Length > 0 && CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    private static string Normalize(string code)
    {
        StringBuilder builder = new StringBuilder(code.Length);
        foreach (char c in code)
        {
            if (c != '-' && !char.IsWhiteSpace(c))
            {
                builder.Append(char.ToUpperInvariant(c));
            }
        }
        return builder.ToString();
    }

    // ~59 bits, shown as XXXX-XXXX-XXXX. Guessing is also rate-limited.
    private static string GenerateCode()
    {
        char[] chars = RandomNumberGenerator.GetItems<char>(CodeAlphabet, CodeLength);
        return $"{new string(chars, 0, 4)}-{new string(chars, 4, 4)}-{new string(chars, 8, 4)}";
    }
}

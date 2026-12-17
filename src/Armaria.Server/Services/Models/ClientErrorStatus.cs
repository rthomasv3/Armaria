namespace Armaria.Server.Services.Models;

public enum ClientErrorStatus
{
    Logged,
    // Nothing to log: no message.
    Empty,
    // This user has sent too many within a minute; it was dropped.
    TooMany,
}

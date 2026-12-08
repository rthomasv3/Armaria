using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Services.Models;

public sealed class UserResult
{
    public UserStatus Status { get; set; }
    // The saved user. Null unless Success.
    public UserSummaryData User { get; set; }
}

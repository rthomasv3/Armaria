using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services.Abstractions;

// The one place that decides what a user may do.
public interface IPermissionService
{
    bool Can(UserData user, Permission permission);
}

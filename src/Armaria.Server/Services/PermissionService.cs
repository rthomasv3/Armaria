using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

// v1: decided by role - admins can do everything, users nothing on this list.
// Per-user flags (e.g. "can edit shared metadata") change only this class.
public sealed class PermissionService : IPermissionService
{
    public bool Can(UserData user, Permission permission)
    {
        bool allowed;
        switch (permission)
        {
            case Permission.ManageLibraries:
            case Permission.ViewLogs:
            case Permission.ManageUsers:
            case Permission.ViewUpdates:
                allowed = user.Role == UserRole.Admin;
                break;
            case Permission.EditMetadata:
                allowed = true;
                break;
            default:
                allowed = false;
                break;
        }
        return allowed;
    }
}

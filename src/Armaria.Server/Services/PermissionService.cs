using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Services;

// Admins can do everything. Users can edit metadata, and upload when an admin has switched
// that on for them (UserData.CanUpload); the rest is for admins only. Another per-user
// switch changes only this class.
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
            case Permission.Upload:
                allowed = user.Role == UserRole.Admin || user.CanUpload;
                break;
            default:
                allowed = false;
                break;
        }
        return allowed;
    }
}

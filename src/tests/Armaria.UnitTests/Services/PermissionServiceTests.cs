using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services;
using Armaria.Server.Services.Models;
using Xunit;

namespace Armaria.UnitTests.Services;

public sealed class PermissionServiceTests
{
    [Fact]
    public void ManageLibraries_AdminOnly()
    {
        PermissionService permissions = new PermissionService();

        Assert.True(permissions.Can(new UserData { Role = UserRole.Admin }, Permission.ManageLibraries));
        Assert.False(permissions.Can(new UserData { Role = UserRole.User }, Permission.ManageLibraries));
    }

    [Fact]
    public void ViewLogs_AdminOnly()
    {
        PermissionService permissions = new PermissionService();

        Assert.True(permissions.Can(new UserData { Role = UserRole.Admin }, Permission.ViewLogs));
        Assert.False(permissions.Can(new UserData { Role = UserRole.User }, Permission.ViewLogs));
    }

    [Fact]
    public void ManageUsers_AdminOnly()
    {
        PermissionService permissions = new PermissionService();

        Assert.True(permissions.Can(new UserData { Role = UserRole.Admin }, Permission.ManageUsers));
        Assert.False(permissions.Can(new UserData { Role = UserRole.User }, Permission.ManageUsers));
    }

    [Fact]
    public void ViewUpdates_AdminOnly()
    {
        PermissionService permissions = new PermissionService();

        Assert.True(permissions.Can(new UserData { Role = UserRole.Admin }, Permission.ViewUpdates));
        Assert.False(permissions.Can(new UserData { Role = UserRole.User }, Permission.ViewUpdates));
    }

    [Fact]
    public void Upload_Admins_AndUsersWithTheSwitch()
    {
        PermissionService permissions = new PermissionService();

        Assert.True(permissions.Can(new UserData { Role = UserRole.Admin }, Permission.Upload));
        Assert.True(permissions.Can(new UserData { Role = UserRole.User, CanUpload = true }, Permission.Upload));
        Assert.False(permissions.Can(new UserData { Role = UserRole.User }, Permission.Upload));
    }
}

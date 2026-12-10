using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.V1;

// Data -> Response mapping shared by the setup and session endpoints.
internal static class SessionMapping
{
    public static SessionResponse ToResponse(SessionData session, UserData user, DeviceData device, IPermissionService permissions)
    {
        return new SessionResponse
        {
            Id = session.Id,
            ExpiresAt = session.ExpiresAt,
            User = new UserResponse
            {
                Id = user.Id,
                Username = user.Username,
                Role = user.Role == UserRole.Admin ? "admin" : "user",
                CanUpload = permissions.Can(user, Permission.Upload),
            },
            Device = new DeviceResponse
            {
                Id = device.Id,
                Name = device.Name,
                Type = device.Type == DeviceType.EReader ? "ereader" : "app",
            },
        };
    }
}

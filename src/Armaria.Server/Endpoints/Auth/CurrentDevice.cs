using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Armaria.Server.DataAccess.Data;

namespace Armaria.Server.Endpoints.Auth;

// The e-reader signed in to a device protocol, attached by DeviceAuthenticationMiddleware.
// Handlers take it as a parameter, as they do CurrentSession.
public sealed class CurrentDevice
{
    public CurrentDevice(UserData user, DeviceData device)
    {
        User = user;
        Device = device;
    }

    public UserData User { get; }
    public DeviceData Device { get; }

    public static ValueTask<CurrentDevice> BindAsync(HttpContext context)
    {
        return ValueTask.FromResult(context.Features.Get<CurrentDevice>());
    }
}

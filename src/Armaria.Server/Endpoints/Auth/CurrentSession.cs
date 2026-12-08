using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.Auth;

// The signed-in session, attached to the request by SessionAuthenticationMiddleware.
// Handlers take it as a parameter (bound through BindAsync), so unit tests can pass one in.
public sealed class CurrentSession
{
    public SessionData Session { get; }
    public UserData User { get; }
    public DeviceData Device { get; }

    public CurrentSession(AuthenticatedSession authenticated)
    {
        Session = authenticated.Session;
        User = authenticated.User;
        Device = authenticated.Device;
    }

    public static ValueTask<CurrentSession> BindAsync(HttpContext context)
    {
        return ValueTask.FromResult(context.Features.Get<CurrentSession>());
    }
}

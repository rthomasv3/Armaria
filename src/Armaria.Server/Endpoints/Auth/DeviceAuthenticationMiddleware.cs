using System;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Armaria.Server.Devices;
using Armaria.Server.Endpoints.KoSync;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.Auth;

// Signs e-readers in to the device protocols (endpoints marked RequireDevicePassword) with
// a username and device password, on every request.
// OPDS sends HTTP Basic auth: a request without it gets the 401 challenge that makes an
// app ask. KOReader sync sends x-auth-user and x-auth-key, and shows a refusal's `message`.
// A failure answers after the service's slowdown; a locked-out address gets 429.
public sealed class DeviceAuthenticationMiddleware
{
    public const string Realm = "Armaria";
    public const string FailedMessage =
        "Unknown username or wrong device password. Add an e-reader in Armaria (Settings → Devices) and use the password it shows.";
    public const string LockedOutMessage = "Too many failed sign-ins from this address. Try again in 15 minutes.";

    private readonly RequestDelegate _next;

    public DeviceAuthenticationMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, IDeviceSignInService signIn)
    {
        DeviceProtocol protocol = context.GetEndpoint()?.Metadata.GetMetadata<DeviceProtocol>();
        if (protocol == null)
        {
            await _next(context);
            return;
        }

        (string username, string key) = protocol.Credentials == DeviceCredentials.Basic ? ReadBasic(context) : ReadKoReader(context);
        if (username == null)
        {
            await Refuse(context, protocol, StatusCodes.Status401Unauthorized, FailedMessage);
            return;
        }

        DeviceSignIn result = signIn.Verify(username, key, RateLimits.ClientAddress(context));
        switch (result.Status)
        {
            case DeviceSignInStatus.Success:
                context.Features.Set(new CurrentDevice(result.User, result.Device));
                await _next(context);
                break;
            case DeviceSignInStatus.LockedOut:
                await Refuse(context, protocol, StatusCodes.Status429TooManyRequests, LockedOutMessage);
                break;
            default:
                await Task.Delay(signIn.FailureDelay, context.RequestAborted);
                await Refuse(context, protocol, StatusCodes.Status401Unauthorized, FailedMessage);
                break;
        }
    }

    // "Authorization: Basic base64(username:password)"; the password becomes the MD5 key the
    // device's hash is made from. (null, null) when there's none or it isn't readable.
    private static (string, string) ReadBasic(HttpContext context)
    {
        (string, string) credentials = (null, null);
        string header = context.Request.Headers.Authorization;
        const string scheme = "Basic ";
        if (header != null && header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                string decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header.Substring(scheme.Length).Trim()));
                int colon = decoded.IndexOf(':');
                if (colon > 0)
                {
                    credentials = (decoded.Substring(0, colon), DevicePasswords.Key(decoded.Substring(colon + 1)));
                }
            }
            catch (FormatException)
            {
                // Not base64: no credentials.
            }
        }
        return credentials;
    }

    private static (string, string) ReadKoReader(HttpContext context)
    {
        string user = context.Request.Headers["x-auth-user"];
        string key = context.Request.Headers["x-auth-key"];
        return string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(key) ? (null, null) : (user, key);
    }

    private static Task Refuse(HttpContext context, DeviceProtocol protocol, int status, string message)
    {
        Task written;
        if (protocol.Credentials == DeviceCredentials.Basic)
        {
            if (status == StatusCodes.Status401Unauthorized)
            {
                context.Response.Headers.WWWAuthenticate = $"Basic realm=\"{Realm}\", charset=\"UTF-8\"";
            }
            written = ApiProblems.Create(status, status == StatusCodes.Status401Unauthorized ? "not-signed-in" : "too-many-attempts", message)
                .ExecuteAsync(context);
        }
        else
        {
            written = KoSyncResults.Message(status, KoSyncResults.Unauthorized, message).ExecuteAsync(context);
        }
        return written;
    }
}

using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.Auth;

// Default-deny: every endpoint needs a valid session unless it's marked .AllowAnonymous()
// (setup, sign-in, the web app's index.html). One check for both ways of carrying the
// token - the web app's cookie and a native app's "Authorization: Bearer" header.
// Endpoints marked .RequirePermission(...) are then checked against IPermissionService:
// 403 when the user's role can't do that. (Something the user can't see is different: it
// 404s, so its existence isn't revealed.)
public sealed class SessionAuthenticationMiddleware
{
    private readonly RequestDelegate _next;

    public SessionAuthenticationMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, ISessionService sessions, IPermissionService permissions)
    {
        Endpoint endpoint = context.GetEndpoint();
        // No endpoint means nothing will handle the request (a 404 follows); static files
        // were already served by the middleware before this one. Device protocols (OPDS,
        // KOReader sync) sign in with device passwords instead (DeviceAuthenticationMiddleware),
        // never with an app session.
        bool anonymous = endpoint == null || endpoint.Metadata.GetMetadata<IAllowAnonymous>() != null
            || endpoint.Metadata.GetMetadata<DeviceProtocol>() != null;

        bool authenticated = anonymous;
        bool permitted = true;
        if (!anonymous)
        {
            string headerToken = ReadBearerToken(context);
            string cookieToken = headerToken == null ? SessionCookie.Read(context) : null;
            AuthenticatedSession session = sessions.Validate(headerToken ?? cookieToken);
            if (session != null)
            {
                authenticated = true;
                context.Features.Set(new CurrentSession(session));
                RequiredPermission required = endpoint.Metadata.GetMetadata<RequiredPermission>();
                permitted = required == null || permissions.Can(session.User, required.Permission);
                if (session.Renewed && cookieToken != null)
                {
                    // Slide the cookie's own expiry along with the session's.
                    SessionCookie.Write(context, cookieToken, session.Session.ExpiresAt);
                }
            }
            else if (cookieToken != null)
            {
                // Expired or signed out elsewhere: drop the dead cookie.
                SessionCookie.Clear(context);
            }
        }

        if (!authenticated)
        {
            await ApiProblems.NotSignedIn().ExecuteAsync(context);
        }
        else if (!permitted)
        {
            await ApiProblems.Forbidden().ExecuteAsync(context);
        }
        else
        {
            await _next(context);
        }
    }

    private static string ReadBearerToken(HttpContext context)
    {
        string token = null;
        string header = context.Request.Headers.Authorization;
        const string scheme = "Bearer ";
        if (header != null && header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
        {
            token = header.Substring(scheme.Length).Trim();
            if (token.Length == 0)
            {
                token = null;
            }
        }
        return token;
    }
}

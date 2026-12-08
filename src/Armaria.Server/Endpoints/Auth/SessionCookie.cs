using System;
using Microsoft.AspNetCore.Http;

namespace Armaria.Server.Endpoints.Auth;

// The web app's session cookie. HttpOnly, so page scripts never see the token.
// SameSite=Lax plus JSON-only request bodies is the CSRF protection: a cross-site form
// post can't send this cookie or a JSON body. Secure whenever the request came over
// HTTPS (plain HTTP on a LAN still works).
public static class SessionCookie
{
    public const string Name = "armaria_session";

    public static string Read(HttpContext context)
    {
        string token = context.Request.Cookies[Name];
        return string.IsNullOrEmpty(token) ? null : token;
    }

    public static void Write(HttpContext context, string token, long expiresAt)
    {
        CookieOptions options = CreateOptions(context);
        options.Expires = DateTimeOffset.FromUnixTimeMilliseconds(expiresAt);
        context.Response.Cookies.Append(Name, token, options);
    }

    public static void Clear(HttpContext context)
    {
        context.Response.Cookies.Delete(Name, CreateOptions(context));
    }

    private static CookieOptions CreateOptions(HttpContext context)
    {
        return new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = context.Request.IsHttps,
            Path = "/",
            IsEssential = true,
        };
    }
}

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints;

// Cover images: /covers/<id>.jpg, /covers/<id>-600.jpg, /covers/<id>-300.jpg.
// No sign-in (by design: the random ids can't be enumerated, and covers must work for
// OPDS thumbnails and offline caching), cached forever (a changed cover gets a new id).
// Unversioned and outside /api: these are plain image files.
public static class CoverEndpoints
{
    public static void MapCoverEndpoints(this WebApplication app)
    {
        app.MapGet("/covers/{file}", GetCover).AllowAnonymous();
    }

    public static string Url(string publicId, CoverSize size)
    {
        string suffix = size switch
        {
            CoverSize.Medium => "-600",
            CoverSize.Small => "-300",
            _ => "",
        };
        return $"/covers/{publicId}{suffix}.jpg";
    }

    // GET /covers/{file}
    public static IResult GetCover(string file, ICoverService covers, HttpContext context)
    {
        IResult result = ApiProblems.NotFound();
        if (TryParse(file, out string publicId, out CoverSize size))
        {
            string path = covers.GetCoverFile(publicId, size);
            if (path != null)
            {
                context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
                result = Results.File(path, "image/jpeg");
            }
        }
        return result;
    }

    // "<32 hex>.jpg", "<32 hex>-600.jpg" or "<32 hex>-300.jpg". The id itself is checked by
    // the cover service.
    public static bool TryParse(string file, out string publicId, out CoverSize size)
    {
        publicId = null;
        size = CoverSize.Full;
        bool parsed = false;
        if (file != null && file.EndsWith(".jpg", System.StringComparison.Ordinal))
        {
            string name = file.Substring(0, file.Length - 4);
            if (name.EndsWith("-300", System.StringComparison.Ordinal))
            {
                size = CoverSize.Small;
                name = name.Substring(0, name.Length - 4);
            }
            else if (name.EndsWith("-600", System.StringComparison.Ordinal))
            {
                size = CoverSize.Medium;
                name = name.Substring(0, name.Length - 4);
            }
            publicId = name;
            parsed = true;
        }
        return parsed;
    }
}

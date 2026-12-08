using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.V1;

// The reader's settings for the signed-in device: per user,
// per device, so they're always the session's own device.
public static class ReadingSettingsEndpoints
{
    public static void MapReadingSettingsEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/reading-settings/v1");
        group.MapGet("", GetSettings);
        group.MapPut("", SaveSettings);
    }

    // GET /api/reading-settings/v1 - this device's settings, or the defaults.
    public static IResult GetSettings(IReadingSettingsService settings, CurrentSession current)
    {
        return Results.Ok(ToResponse(settings.Get(current.Device)));
    }

    // PUT /api/reading-settings/v1 - replaces this device's whole set.
    public static IResult SaveSettings(ReadingSettingsRequest request, IReadingSettingsService settings, CurrentSession current)
    {
        IResult result;
        string missing = Missing(request);
        if (missing != null)
        {
            result = Invalid($"Send every setting: {missing} is missing.");
        }
        else
        {
            ReadingSettingsResult saved = settings.Save(current.Device, FromRequest(request));
            result = saved.Problem == null ? Results.Ok(ToResponse(saved.Settings)) : Invalid($"Check the settings: {saved.Problem}.");
        }
        return result;
    }

    internal static ReadingSettingsResponse ToResponse(ReadingSettingsData data)
    {
        return new ReadingSettingsResponse
        {
            Theme = data.Theme,
            Tint = data.Tint,
            Font = data.Font,
            Size = data.Size,
            Spacing = data.Spacing,
            Margins = data.Margins,
            Align = data.Align,
            Hyphenate = data.Hyphenate,
            Layout = data.Layout,
            Spreads = data.Spreads,
            Animated = data.Animated,
            ShowTime = data.ShowTime,
            ShowPercent = data.ShowPercent,
            ShowBar = data.ShowBar,
            PdfLayout = data.PdfLayout,
            PdfDarkPages = data.PdfDarkPages,
            ComicDirection = data.ComicDirection,
            ComicLayout = data.ComicLayout,
            ComicShift = data.ComicShift,
            UpdatedAt = data.UpdatedAt == 0 ? null : data.UpdatedAt,
        };
    }

    // The first required setting left out, or null.
    private static string Missing(ReadingSettingsRequest request)
    {
        string missing = null;
        if (request.Tint == null)
        {
            missing = "tint";
        }
        else if (request.Font == null)
        {
            missing = "font";
        }
        else if (request.Size == null)
        {
            missing = "size";
        }
        else if (request.Spacing == null)
        {
            missing = "spacing";
        }
        else if (request.Margins == null)
        {
            missing = "margins";
        }
        else if (request.Align == null)
        {
            missing = "align";
        }
        else if (request.Hyphenate == null)
        {
            missing = "hyphenate";
        }
        else if (request.Layout == null)
        {
            missing = "layout";
        }
        else if (request.Spreads == null)
        {
            missing = "spreads";
        }
        else if (request.Animated == null)
        {
            missing = "animated";
        }
        else if (request.ShowTime == null)
        {
            missing = "showTime";
        }
        else if (request.ShowPercent == null)
        {
            missing = "showPercent";
        }
        else if (request.ShowBar == null)
        {
            missing = "showBar";
        }
        else if (request.PdfLayout == null)
        {
            missing = "pdfLayout";
        }
        else if (request.PdfDarkPages == null)
        {
            missing = "pdfDarkPages";
        }
        else if (request.ComicDirection == null)
        {
            missing = "comicDirection";
        }
        else if (request.ComicLayout == null)
        {
            missing = "comicLayout";
        }
        else if (request.ComicShift == null)
        {
            missing = "comicShift";
        }
        return missing;
    }

    private static ReadingSettingsData FromRequest(ReadingSettingsRequest request)
    {
        return new ReadingSettingsData
        {
            Theme = request.Theme,
            Tint = request.Tint.Value,
            Font = request.Font,
            Size = request.Size.Value,
            Spacing = request.Spacing,
            Margins = request.Margins,
            Align = request.Align,
            Hyphenate = request.Hyphenate.Value,
            Layout = request.Layout,
            Spreads = request.Spreads.Value,
            Animated = request.Animated.Value,
            ShowTime = request.ShowTime.Value,
            ShowPercent = request.ShowPercent.Value,
            ShowBar = request.ShowBar.Value,
            PdfLayout = request.PdfLayout,
            PdfDarkPages = request.PdfDarkPages.Value,
            ComicDirection = request.ComicDirection,
            ComicLayout = request.ComicLayout,
            ComicShift = request.ComicShift.Value,
        };
    }

    private static IResult Invalid(string detail)
    {
        return ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-settings", detail);
    }
}

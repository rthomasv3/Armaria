using System.Globalization;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.KoSync;

// KOReader's progress sync protocol, under /kosync (as kosync-conformance's SPEC.md
// describes it). KOReader's "Custom sync server"
// setting takes this base address and adds the paths itself:
//   GET  /healthcheck                  { "state": "OK" }
//   POST /users/create                 refused: accounts are made in Armaria
//   GET  /users/auth                   the Login button
//   PUT  /syncs/progress               a push
//   GET  /syncs/progress/{document}    a pull
// Plus one of our own, for Armaria's KOReader plugin, which reads kosync's settings for the
// address and sign-in:
//   PUT  /syncs/status                 a book status set on the e-reader
// Everything but the first two signs in with the username and an e-reader's device password
// (x-auth-user, x-auth-key = md5 of the password). Requests are served whatever their Accept
// and Content-Type, as the reference server does for Content-Type and as clients other than
// KOReader need for Accept.
public static class KoSyncEndpoints
{
    public const string RegistrationMessage =
        "Accounts are made in Armaria. Add an e-reader in Settings → Devices, then log in here with your username and the password it shows.";

    public static void MapKoSyncEndpoints(this WebApplication app)
    {
        RouteGroupBuilder open = app.MapGroup("/kosync").AllowAnonymous();
        open.MapGet("/healthcheck", Healthcheck);
        open.MapPost("/users/create", Register);

        RouteGroupBuilder group = app.MapGroup("/kosync").RequireDevicePassword(DeviceCredentials.KoReader);
        group.MapGet("/users/auth", Authorize);
        group.MapPut("/syncs/progress", Push);
        group.MapGet("/syncs/progress/{document}", Pull);
        group.MapPut("/syncs/status", SetStatus);
    }

    // GET /kosync/healthcheck
    public static IResult Healthcheck()
    {
        return KoSyncResults.Json(StatusCodes.Status200OK, new KoSyncState { State = "OK" });
    }

    // POST /kosync/users/create - KOReader's Register button. 402 with code 2005 is the
    // reference server's "registration is disabled"; KOReader shows the message.
    public static IResult Register()
    {
        return KoSyncResults.Message(StatusCodes.Status402PaymentRequired, KoSyncResults.RegistrationDisabled, RegistrationMessage);
    }

    // GET /kosync/users/auth - KOReader's Login button: 200 { "authorized": "OK" } once the
    // middleware has signed the e-reader in.
    public static IResult Authorize()
    {
        return KoSyncResults.Json(StatusCodes.Status200OK, new KoSyncAuthorized { Authorized = "OK" });
    }

    // PUT /kosync/syncs/progress - { document, progress, percentage, device, device_id? }.
    // Checked as the reference server checks it (403 for a missing field); after that it's
    // always 200 { document, timestamp }, saved or not (see IKoSyncService.Push).
    public static async Task<IResult> Push(HttpContext context, IKoSyncService sync, CurrentDevice current)
    {
        (JsonDocument body, IResult refused) = await ReadBody(context);
        if (refused != null)
        {
            return refused;
        }

        using (body)
        {
            JsonElement root = body.RootElement;
            string document = Text(root, "document");
            string progress = Text(root, "progress");
            string device = Text(root, "device");
            double? percentage = Number(root, "percentage");
            if (progress == null || device == null || percentage == null)
            {
                return KoSyncResults.Message(StatusCodes.Status403Forbidden, KoSyncResults.InvalidRequest, "Invalid request");
            }

            long timestamp = sync.Push(current.User, current.Device, new KoSyncPush
            {
                Document = document,
                Progress = progress,
                Percentage = percentage.Value,
                Device = device,
                DeviceId = Text(root, "device_id"),
            });
            return KoSyncResults.Json(StatusCodes.Status200OK, new KoSyncSaved { Document = document, Timestamp = timestamp });
        }
    }

    // GET /kosync/syncs/progress/{document} - the place, or 200 {} when there's none (KOReader
    // tells "no progress yet" by the missing percentage; anything but 200 is a sync error).
    public static IResult Pull(string document, IKoSyncService sync, CurrentDevice current)
    {
        KoSyncPosition position = sync.Pull(current.User, current.Device, document);
        return position == null
            ? Results.Content("{}", "application/json")
            : KoSyncResults.Json(StatusCodes.Status200OK, new KoSyncProgress
            {
                Document = document,
                Progress = position.Progress,
                Percentage = position.Percentage,
                Device = position.Device,
                DeviceId = position.DeviceId,
                Timestamp = position.Timestamp,
            });
    }

    // PUT /kosync/syncs/status - { document, status }, status in KOReader's words ("complete",
    // "new" for Reset, "reading", "abandoned"). Checked like a push; after that always
    // 200 { document, timestamp }, whatever it changed (see IKoSyncService.SetStatus).
    public static async Task<IResult> SetStatus(HttpContext context, IKoSyncService sync, CurrentDevice current)
    {
        (JsonDocument body, IResult refused) = await ReadBody(context);
        if (refused != null)
        {
            return refused;
        }

        using (body)
        {
            string document = Text(body.RootElement, "document");
            string status = Text(body.RootElement, "status");
            if (status == null)
            {
                return KoSyncResults.Message(StatusCodes.Status403Forbidden, KoSyncResults.InvalidRequest, "Invalid request");
            }
            long timestamp = sync.SetStatus(current.User, current.Device, document, status);
            return KoSyncResults.Json(StatusCodes.Status200OK, new KoSyncSaved { Document = document, Timestamp = timestamp });
        }
    }

    // A JSON object body with a document id, or the refusal to send: 400 for a body that
    // isn't JSON or isn't an object, 403 for a missing document (as the reference server).
    private static async Task<(JsonDocument Body, IResult Refused)> ReadBody(HttpContext context)
    {
        JsonDocument body;
        try
        {
            body = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
        }
        catch (JsonException)
        {
            return (null, KoSyncResults.Message(StatusCodes.Status400BadRequest, KoSyncResults.InvalidJson, "The body isn't JSON."));
        }

        IResult refused = null;
        if (body.RootElement.ValueKind != JsonValueKind.Object)
        {
            refused = KoSyncResults.Message(StatusCodes.Status400BadRequest, KoSyncResults.NotAnObject, "The body isn't a JSON object.");
        }
        else
        {
            string document = Text(body.RootElement, "document");
            if (string.IsNullOrEmpty(document) || document.Contains(':'))
            {
                refused = KoSyncResults.Message(StatusCodes.Status403Forbidden, KoSyncResults.NoDocument, "Field 'document' not provided.");
            }
        }
        if (refused != null)
        {
            body.Dispose();
            body = null;
        }
        return (body, refused);
    }

    // A string field; null when it's missing or not a string.
    private static string Text(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    // A number, or a string holding one (the reference server takes either); null otherwise.
    private static double? Number(JsonElement root, string name)
    {
        double? number = null;
        if (root.TryGetProperty(name, out JsonElement value))
        {
            if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double n))
            {
                number = n;
            }
            else if (value.ValueKind == JsonValueKind.String
                && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
            {
                number = parsed;
            }
        }
        return number;
    }
}

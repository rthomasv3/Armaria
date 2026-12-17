using System;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.V1;

// The web app's own errors, sent by any signed-in user's browser to be written to the
// server's log (Settings → Logs).
public static class ClientErrorEndpoints
{
    // A report is a message, a stack and a few short details; anything bigger isn't read.
    public const int MaxBodyBytes = 16 * 1024;

    public static void MapClientErrorEndpoints(this WebApplication app)
    {
        app.MapPost("/api/client-errors/v1", Report);
    }

    // POST /api/client-errors/v1 - { message, stack, source, page, version, screen,
    // installed, at }; only the message is required. 204 once it's in the log. The body is
    // read here, not bound, so its size can be limited first; that leaves the JSON-only
    // rule (half of the cross-site protection, see SessionCookie) to be kept here too.
    public static async Task<IResult> Report(HttpContext context, IClientErrorService errors, CurrentSession current)
    {
        IResult result;
        byte[] body = null;
        bool json = context.Request.HasJsonContentType();
        if (json && !(context.Request.ContentLength > MaxBodyBytes))
        {
            body = await ReadBody(context);
        }
        if (!json)
        {
            result = ApiProblems.Create(StatusCodes.Status415UnsupportedMediaType, "unsupported-media-type",
                "Send the report as application/json.");
        }
        else if (body == null)
        {
            result = ApiProblems.Create(StatusCodes.Status413PayloadTooLarge, "report-too-large",
                $"An error report is at most {MaxBodyBytes / 1024} KB.");
        }
        else
        {
            ClientErrorReport report = Parse(body);
            ClientErrorStatus status = report == null ? ClientErrorStatus.Empty : errors.Report(current.User, current.Device, report);
            switch (status)
            {
                case ClientErrorStatus.Logged:
                    result = Results.NoContent();
                    break;
                case ClientErrorStatus.TooMany:
                    result = ApiProblems.Create(StatusCodes.Status429TooManyRequests, "too-many-requests",
                        "Too many error reports within a minute.");
                    break;
                default:
                    result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-report",
                        "Send a JSON object with a message.");
                    break;
            }
        }
        return result;
    }

    // The body, or null when it's longer than the limit (the rest is left unread).
    private static async Task<byte[]> ReadBody(HttpContext context)
    {
        byte[] buffer = new byte[MaxBodyBytes + 1];
        int length = 0;
        int read;
        do
        {
            read = await context.Request.Body.ReadAsync(buffer.AsMemory(length), context.RequestAborted);
            length += read;
        }
        while (read > 0 && length < buffer.Length);
        return length > MaxBodyBytes ? null : buffer.AsSpan(0, length).ToArray();
    }

    // Null for anything that isn't a JSON object, or has text that isn't whole (half of a
    // character pair, or bytes that aren't UTF-8: the parser lets those through and reading
    // the string is what fails). A field of the wrong type is left out.
    private static ClientErrorReport Parse(byte[] body)
    {
        ClientErrorReport report = null;
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);
            JsonElement root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                report = new ClientErrorReport
                {
                    Message = Text(root, "message"),
                    Stack = Text(root, "stack"),
                    Source = Text(root, "source"),
                    Page = Text(root, "page"),
                    Version = Text(root, "version"),
                    Screen = Text(root, "screen"),
                    Installed = root.TryGetProperty("installed", out JsonElement installed) && installed.ValueKind == JsonValueKind.True,
                    At = root.TryGetProperty("at", out JsonElement at) && at.ValueKind == JsonValueKind.Number && at.TryGetInt64(out long ms) ? ms : null,
                };
            }
        }
        catch (JsonException)
        {
            // Not JSON.
        }
        catch (InvalidOperationException)
        {
            // Text that can't be read as a string.
            report = null;
        }
        return report;
    }

    private static string Text(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}

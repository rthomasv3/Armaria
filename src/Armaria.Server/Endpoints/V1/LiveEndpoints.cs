using System;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Live;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.V1;

// The live-updates WebSocket: the signed-in app opens one and receives hints (see
// LiveHub). The session cookie (or header) is checked by the usual middleware before the
// upgrade. The app never sends anything; the loop only waits for the close.
// A session that ends closes its connections through the hub, which can only close the
// ones on its list. One that ended after the middleware's check and before the connection
// was listed was never closed, so the session is looked up again once it's listed. Ending
// a session deletes it first and tells the hub second, so one or the other always sees it.
public static class LiveEndpoints
{
    public const string Path = "/api/live/v1";

    public static void MapLiveEndpoints(this WebApplication app)
    {
        app.Map(Path, Connect);
    }

    public static async Task Connect(HttpContext context, CurrentSession current, LiveHub hub, IPermissionService permissions,
        ISessionService sessions, IHostApplicationLifetime lifetime)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            await ApiProblems.Create(StatusCodes.Status400BadRequest, "websocket-required", "Open this as a WebSocket.")
                .ExecuteAsync(context);
        }
        else if (!SameOrigin(context))
        {
            // A cookie-signed WebSocket must come from the app's own pages, never another site's.
            await ApiProblems.Create(StatusCodes.Status403Forbidden, "forbidden", "Wrong origin.").ExecuteAsync(context);
        }
        else
        {
            using WebSocket socket = await context.WebSockets.AcceptWebSocketAsync();
            long id = hub.Add(socket, current.User.Id, current.Session.Id, current.Device.Id, permissions.Can(current.User, Permission.ManageLibraries));
            using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(
                context.RequestAborted, lifetime.ApplicationStopping);
            try
            {
                if (sessions.StillOpen(current.Session))
                {
                    await WaitForClose(socket, stop.Token);
                }
            }
            catch (Exception e) when (e is WebSocketException or OperationCanceledException)
            {
                // The connection dropped or the server is stopping: nothing to do.
            }
            finally
            {
                hub.Remove(id);
            }
        }
    }

    private static async Task WaitForClose(WebSocket socket, CancellationToken token)
    {
        byte[] buffer = new byte[256];
        bool open = true;
        while (open)
        {
            WebSocketReceiveResult received = await socket.ReceiveAsync(buffer, token);
            if (received.MessageType == WebSocketMessageType.Close)
            {
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, token);
                open = false;
            }
        }
    }

    // No Origin header (a native app) is fine; a browser's must be this server.
    private static bool SameOrigin(HttpContext context)
    {
        string origin = context.Request.Headers.Origin;
        bool same = string.IsNullOrEmpty(origin);
        if (!same && Uri.TryCreate(origin, UriKind.Absolute, out Uri parsed))
        {
            same = string.Equals(parsed.Authority, context.Request.Host.Value, StringComparison.OrdinalIgnoreCase);
        }
        return same;
    }
}

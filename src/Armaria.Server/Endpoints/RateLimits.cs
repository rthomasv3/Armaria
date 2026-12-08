using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Armaria.Server.Logging.Abstractions;

namespace Armaria.Server.Endpoints;

// Rate limit policies, applied per endpoint with .RequireRateLimiting(...).
public static class RateLimits
{
    // Password and setup-code guessing: a few tries per minute per client IP.
    public const string SignIn = "sign-in";
    public const int SignInPermitsPerMinute = 10;

    public static void AddArmariaRateLimits(this IServiceCollection services)
    {
        services.AddSingleton<RejectionLog>();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = LogRejected;
            options.AddPolicy(SignIn, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientAddress(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = SignInPermitsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
        });
    }

    // IPv4 clients on a dual-stack socket show as ::ffff:1.2.3.4; use the plain form.
    public static string ClientAddress(HttpContext context)
    {
        System.Net.IPAddress address = context.Connection.RemoteIpAddress;
        if (address != null && address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }
        return address?.ToString() ?? "unknown";
    }

    private static ValueTask LogRejected(OnRejectedContext rejected, CancellationToken cancel)
    {
        HttpContext context = rejected.HttpContext;
        string address = ClientAddress(context);
        long now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow().ToUnixTimeMilliseconds();
        if (context.RequestServices.GetRequiredService<RejectionLog>().ShouldLog(address, now))
        {
            ILogService log = context.RequestServices.GetRequiredService<ILogService>();
            log.Warn($"Too many sign-in attempts from {address}; refusing them for up to a minute");
        }
        return ValueTask.CompletedTask;
    }

    // When each client was last logged as rate limited, so a flood of rejected requests
    // writes one warning a minute, not one per request.
    public sealed class RejectionLog
    {
        private const long IntervalMs = 60_000;
        private const int MaxClients = 1000;

        private readonly ConcurrentDictionary<string, long> _lastLogged = new ConcurrentDictionary<string, long>();

        public bool ShouldLog(string address, long now)
        {
            bool log = false;
            if (_lastLogged.Count > MaxClients)
            {
                _lastLogged.Clear();
            }
            bool known = _lastLogged.TryGetValue(address, out long last);
            if (!known)
            {
                log = _lastLogged.TryAdd(address, now);
            }
            else if (now - last >= IntervalMs)
            {
                log = _lastLogged.TryUpdate(address, now, last);
            }
            return log;
        }
    }
}

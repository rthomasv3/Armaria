using System.Text.Json.Serialization.Metadata;
using System.Threading.Tasks;
using GaldrJson;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace Armaria.Server.Endpoints.KoSync;

// KOReader sync's own answers: plain JSON, not the app API's problem bodies. A refusal is
// { "code": 2001, "message": "..." } with the reference server's codes; KOReader never reads
// the code, and shows the message as it is.
public static class KoSyncResults
{
    public const int Unauthorized = 2001;
    public const int InvalidRequest = 2003;
    public const int NoDocument = 2004;
    public const int RegistrationDisabled = 2005;
    public const int InvalidJson = 103;
    public const int NotAnObject = 104;

    public static IResult Message(int status, int code, string message)
    {
        return Json(status, new KoSyncMessage { Code = code, Message = message });
    }

    public static IResult Json<T>(int status, T value)
    {
        return new JsonStatusResult<T>(status, value);
    }

    // Writes with the app's JSON options (GaldrJson's resolver), at any status code.
    private sealed class JsonStatusResult<T> : IResult
    {
        private readonly int _status;
        private readonly T _value;

        public JsonStatusResult(int status, T value)
        {
            _status = status;
            _value = value;
        }

        public Task ExecuteAsync(HttpContext context)
        {
            JsonOptions options = context.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value;
            JsonTypeInfo<T> info = (JsonTypeInfo<T>)options.SerializerOptions.GetTypeInfo(typeof(T));
            return Results.Json(_value, info, statusCode: _status).ExecuteAsync(context);
        }
    }
}

[GaldrJsonSerializable]
public sealed class KoSyncMessage
{
    public int Code { get; set; }
    public string Message { get; set; }
}

[GaldrJsonSerializable]
public sealed class KoSyncState
{
    public string State { get; set; }
}

// PUT /syncs/progress's answer.
[GaldrJsonSerializable]
public sealed class KoSyncSaved
{
    public string Document { get; set; }
    public long Timestamp { get; set; }
}

// GET /syncs/progress/{document}'s answer when there's a place.
[GaldrJsonSerializable]
public sealed class KoSyncProgress
{
    public string Document { get; set; }
    public string Progress { get; set; }
    public double Percentage { get; set; }
    public string Device { get; set; }
    [GaldrJsonPropertyName("device_id")]
    public string DeviceId { get; set; }
    public long Timestamp { get; set; }
}

[GaldrJsonSerializable]
public sealed class KoSyncAuthorized
{
    public string Authorized { get; set; }
}

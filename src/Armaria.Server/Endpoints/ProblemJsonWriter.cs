using System.Threading.Tasks;
using GaldrJson;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;

namespace Armaria.Server.Endpoints;

// Writes every problem response - ours from ApiProblems and the framework's own (a
// malformed JSON body, say) - as a ProblemResponse through GaldrJson.
public sealed class ProblemJsonWriter : IProblemDetailsWriter
{
    private readonly GaldrJsonOptions _options;

    public ProblemJsonWriter(GaldrJsonOptions options)
    {
        _options = options;
    }

    public bool CanWrite(ProblemDetailsContext context)
    {
        return true;
    }

    public async ValueTask WriteAsync(ProblemDetailsContext context)
    {
        HttpContext http = context.HttpContext;
        int status = context.ProblemDetails.Status ?? http.Response.StatusCode;
        string code = null;
        if (context.ProblemDetails.Extensions.TryGetValue("code", out object value))
        {
            code = value as string;
        }

        ProblemResponse problem = new ProblemResponse
        {
            Type = context.ProblemDetails.Type,
            Title = context.ProblemDetails.Title ?? ReasonPhrases.GetReasonPhrase(status),
            Status = status,
            Detail = context.ProblemDetails.Detail,
            Code = code ?? ApiProblems.DefaultCode(status),
        };

        http.Response.StatusCode = status;
        http.Response.ContentType = "application/problem+json";
        await http.Response.WriteAsync(global::GaldrJson.GaldrJson.Serialize(problem, _options));
    }
}

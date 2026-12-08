using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Metadata.Models;
using Armaria.Server.Services;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.V1;

// The cover picker, per edition. Responses that change a cover return the book.
public static class BookCoverEndpoints
{
    public static void MapBookCoverEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/books/v1/{id:long}/editions/{editionId:long}");
        group.MapGet("/covers", ListCovers).RequirePermission(Permission.EditMetadata);
        group.MapGet("/covers/embedded", GetEmbeddedCover).RequirePermission(Permission.EditMetadata);
        group.MapPut("/cover", SetCover).RequirePermission(Permission.EditMetadata);
        group.MapPost("/cover", UploadCover).RequirePermission(Permission.EditMetadata);
        group.MapDelete("/cover", RemoveCover).RequirePermission(Permission.EditMetadata);
    }

    // GET .../covers - the choices: current, embedded, Open Library's.
    public static async Task<IResult> ListCovers(long id, long editionId, ICoverPickerService covers, CurrentSession current,
        CancellationToken token)
    {
        CoverOptions options = await covers.ListOptions(id, editionId, current.User, token);
        IResult result;
        if (options.Status == CoverStatus.Success)
        {
            CoverOptionsResponse response = new CoverOptionsResponse
            {
                CurrentCoverUrl = options.CurrentPublicId == null ? null : CoverEndpoints.Url(options.CurrentPublicId, CoverSize.Medium),
                CurrentSource = options.CurrentSource switch
                {
                    CoverSource.Embedded => "embedded",
                    CoverSource.Online => "online",
                    CoverSource.Upload => "upload",
                    _ => null,
                },
                EmbeddedCoverUrl = options.EmbeddedAvailable ? $"/api/books/v1/{id}/editions/{editionId}/covers/embedded" : null,
                OpenLibrary = new List<CoverOptionResponse>(),
                OpenLibraryUnavailable = options.SourceUnavailable,
            };
            foreach (SourceCover cover in options.SourceCovers)
            {
                response.OpenLibrary.Add(new CoverOptionResponse { CoverId = cover.Id, FromEdition = cover.FromEdition, PreviewUrl = cover.PreviewUrl });
            }
            result = Results.Ok(response);
        }
        else
        {
            result = ToProblem(options.Status);
        }
        return result;
    }

    // GET .../covers/embedded - the image inside the edition's file, as it is. Book content,
    // so signed in and never cached publicly.
    public static IResult GetEmbeddedCover(long id, long editionId, ICoverPickerService covers, CurrentSession current, HttpContext context)
    {
        CoverChangeResult embedded = covers.GetEmbedded(id, editionId, current.User);
        IResult result = ToProblem(embedded.Status);
        if (embedded.Status == CoverStatus.Success)
        {
            context.Response.Headers.CacheControl = "private, no-store";
            result = Results.Bytes(embedded.Image, embedded.ContentType);
        }
        return result;
    }

    // PUT .../cover {source, coverId} - the embedded cover or one of Open Library's.
    public static async Task<IResult> SetCover(long id, long editionId, SetCoverRequest request, ICoverPickerService covers,
        CurrentSession current, CancellationToken token)
    {
        CoverChangeResult changed = await covers.SetFromSource(id, editionId, current.User, request.Source, request.CoverId, token);
        return ToResult(changed);
    }

    // POST .../cover - the request body is the image (JPEG, PNG or WebP, up to 20 MB). The
    // format is read from the bytes, never the Content-Type.
    public static async Task<IResult> UploadCover(long id, long editionId, HttpRequest request, ICoverPickerService covers,
        CurrentSession current, CancellationToken token)
    {
        IResult result;
        if (request.ContentLength > CoverPickerService.MaxUploadBytes)
        {
            result = ToProblem(CoverStatus.TooLarge);
        }
        else
        {
            byte[] image = await ReadLimited(request.Body, CoverPickerService.MaxUploadBytes, token);
            result = image == null ? ToProblem(CoverStatus.TooLarge) : ToResult(covers.Upload(id, editionId, current.User, image));
        }
        return result;
    }

    // DELETE .../cover - back to the title-card placeholder.
    public static IResult RemoveCover(long id, long editionId, ICoverPickerService covers, CurrentSession current)
    {
        return ToResult(covers.Remove(id, editionId, current.User));
    }

    // The whole body, or null once it passes the limit (a chunked upload has no length).
    private static async Task<byte[]> ReadLimited(Stream body, int limit, CancellationToken token)
    {
        using MemoryStream copy = new MemoryStream();
        byte[] buffer = new byte[81920];
        bool tooLarge = false;
        int read;
        while (!tooLarge && (read = await body.ReadAsync(buffer, token)) > 0)
        {
            copy.Write(buffer, 0, read);
            tooLarge = copy.Length > limit;
        }
        return tooLarge ? null : copy.ToArray();
    }

    private static IResult ToResult(CoverChangeResult changed)
    {
        return changed.Status == CoverStatus.Success ? Results.Ok(BookEndpoints.ToDetailsResponse(changed.Book)) : ToProblem(changed.Status);
    }

    private static IResult ToProblem(CoverStatus status)
    {
        IResult result;
        switch (status)
        {
            case CoverStatus.NotFound:
                result = ApiProblems.NotFound();
                break;
            case CoverStatus.InvalidSource:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-cover-source", "The source must be \"embedded\" or \"openlibrary\".");
                break;
            case CoverStatus.InvalidCoverId:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-cover-id", "That isn't an Open Library cover id.");
                break;
            case CoverStatus.NoEmbeddedCover:
                result = ApiProblems.Create(StatusCodes.Status409Conflict, "no-embedded-cover", "None of this edition's files has a cover inside.");
                break;
            case CoverStatus.NotAtSource:
                result = ApiProblems.Create(StatusCodes.Status409Conflict, "not-at-source", "Open Library has no such cover.");
                break;
            case CoverStatus.SourceUnavailable:
                result = ApiProblems.Create(StatusCodes.Status502BadGateway, "source-unavailable",
                    "Open Library couldn't be reached. Nothing was changed; try again later.");
                break;
            case CoverStatus.UnsupportedFormat:
                result = ApiProblems.Create(StatusCodes.Status415UnsupportedMediaType, "unsupported-image-format", "Use a JPEG, PNG or WebP image.");
                break;
            case CoverStatus.TooLarge:
                result = ApiProblems.Create(StatusCodes.Status413PayloadTooLarge, "image-too-large",
                    $"Cover images can be up to {CoverPickerService.MaxUploadBytes / (1024 * 1024)} MB.");
                break;
            default:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-image", "That image couldn't be read.");
                break;
        }
        return result;
    }
}

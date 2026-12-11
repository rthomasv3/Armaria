using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;
using Armaria.Server.Storage;

namespace Armaria.Server.Endpoints.V1;

// Adding a file to a library from the app, for users with the Upload permission. The file
// is staged first: started, sent in pieces, previewed, and then cancelled or added.
public static class UploadEndpoints
{
    public static void MapUploadEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/uploads/v1").RequirePermission(Permission.Upload);
        group.MapPost("/check", CheckLibrary);
        group.MapPost("", StartUpload);
        group.MapGet("/{id}", GetUpload);
        group.MapPut("/{id}/content", AppendContent);
        group.MapDelete("/{id}", CancelUpload);
        group.MapPost("/{id}/preview", PreviewUpload);
        group.MapGet("/{id}/cover", GetUploadCover);
        group.MapPost("/{id}/add", AddUpload);
    }

    // POST /api/uploads/v1/check {libraryId, bookId?} - whether the library's folder can be
    // written to right now, tried with a real write. With bookId ("Add a file" on a book),
    // first whether that book can take a file at all. 200 either way: {writable, reason,
    // message}.
    public static IResult CheckLibrary(CheckUploadRequest request, IUploadService uploads, IUploadPlacementService placement,
        CurrentSession current)
    {
        IResult result;
        UploadBookCheck book = request.BookId == null ? null : placement.CheckBook(current.User, request.LibraryId, request.BookId.Value);
        if (book != null && !book.Found)
        {
            result = ApiProblems.NotFound();
        }
        else if (book?.Problem != null)
        {
            result = Results.Ok(new UploadCheckResponse { Writable = false, Reason = "loose-book", Message = book.Problem });
        }
        else
        {
            UploadCheck check = uploads.Check(current.User, request.LibraryId);
            result = !check.Found
                ? ApiProblems.NotFound()
                : Results.Ok(new UploadCheckResponse
                {
                    Writable = check.Writable,
                    Reason = check.Writable ? null : ReasonCode(check.Problem),
                    Message = check.Writable ? null : ReasonMessage(check.Problem),
                });
        }
        return result;
    }

    // POST /api/uploads/v1 {libraryId, fileName, size} - 201 with the upload, its staged file
    // made and empty. This device's earlier upload, if any, is cancelled.
    public static IResult StartUpload(StartUploadRequest request, IUploadService uploads, CurrentSession current)
    {
        UploadResult outcome = uploads.Start(current.User, current.Device.Id, request.LibraryId, request.FileName, request.Size);
        IResult result = outcome.Status == UploadStatus.Success
            ? Results.Created($"/api/uploads/v1/{outcome.Upload.Id}", ToResponse(outcome.Upload))
            : ToProblem(outcome);
        return result;
    }

    // GET /api/uploads/v1/{id} - the upload and how much of it has arrived.
    public static IResult GetUpload(string id, IUploadService uploads, CurrentSession current)
    {
        StagedUpload upload = uploads.Get(current.User, id);
        return upload == null ? ApiProblems.NotFound() : Results.Ok(ToResponse(upload));
    }

    // PUT /api/uploads/v1/{id}/content?offset=N - the piece of the file that starts at
    // offset, as the raw body (at most pieceSize bytes). 200 with the upload: "received" is
    // where the next piece starts. A piece that already arrived changes nothing and is a 200
    // too, so a piece whose answer was lost can simply be sent again.
    public static async Task<IResult> AppendContent(string id, long offset, HttpRequest request, IUploadService uploads,
        CurrentSession current, CancellationToken token)
    {
        IResult result;
        if (request.ContentLength > UploadService.PieceBytes)
        {
            result = ToProblem(new UploadResult { Status = UploadStatus.PieceTooLarge });
        }
        else
        {
            UploadResult outcome = await uploads.Append(current.User, id, offset, request.Body, token);
            result = outcome.Status == UploadStatus.Success ? Results.Ok(ToResponse(outcome.Upload)) : ToProblem(outcome);
        }
        return result;
    }

    // DELETE /api/uploads/v1/{id} - 204; the staged file is deleted.
    public static IResult CancelUpload(string id, IUploadService uploads, CurrentSession current)
    {
        return uploads.Cancel(current.User, id) ? Results.NoContent() : ApiProblems.NotFound();
    }

    // POST /api/uploads/v1/{id}/preview {bookId?, fields?} - reads the file, once every piece
    // has arrived, and says what adding it would do. Without fields the file's own details
    // are used and sent back; with them the outcome is worked out again, so it's called on
    // every edit. 200 even when the file can't be added: the outcome says so. The first
    // call reads and hashes the whole file, which takes a while for a large one on a share.
    public static IResult PreviewUpload(string id, PreviewUploadRequest request, IUploadPlacementService placement, CurrentSession current)
    {
        IResult result;
        UploadFields fields = request.Fields == null ? null : ToFields(request.Fields);
        if (request.Fields != null && fields == null)
        {
            result = InvalidFields();
        }
        else
        {
            UploadPreview preview = placement.Preview(current.User, id, request.BookId, fields);
            result = preview.Status == UploadPreviewStatus.Success ? Results.Ok(ToResponse(preview)) : ToProblem(preview.Status);
        }
        return result;
    }

    // POST /api/uploads/v1/{id}/add {bookId?, fields?} - the same body as the preview: adds
    // the file as that preview says. The file is moved to its place in the library's folder,
    // never over another file, and is in the library at once. 200 {bookId, editionId, title,
    // path}; the upload is over. 409 not-addable when the outcome isn't "add" (preview again
    // to see what it is), name-taken when a file appeared there since, library-not-writable
    // when it couldn't be moved (it stays uploaded, so Add can be pressed again).
    public static IResult AddUpload(string id, PreviewUploadRequest request, IUploadPlacementService placement, CurrentSession current)
    {
        IResult result;
        UploadFields fields = request.Fields == null ? null : ToFields(request.Fields);
        if (request.Fields != null && fields == null)
        {
            result = InvalidFields();
        }
        else
        {
            UploadAddResult added = placement.Add(current.User, id, request.BookId, fields);
            switch (added.Status)
            {
                case UploadAddStatus.Added:
                    result = Results.Ok(new UploadAddedResponse
                    {
                        BookId = added.BookId,
                        EditionId = added.EditionId,
                        Title = added.Title,
                        Path = added.RelativePath,
                    });
                    break;
                case UploadAddStatus.NotReady:
                    result = ToProblem(added.Preview.Status);
                    break;
                case UploadAddStatus.NotAddable:
                    result = ApiProblems.Create(StatusCodes.Status409Conflict, "not-addable", added.Preview.Plan.Title);
                    break;
                case UploadAddStatus.NameTaken:
                    result = ApiProblems.Create(StatusCodes.Status409Conflict, "name-taken",
                        $"A file is already saved as {added.Preview.Plan.RelativePath}. Nothing was added.");
                    break;
                case UploadAddStatus.NotWritable:
                    result = ApiProblems.Create(StatusCodes.Status409Conflict, "library-not-writable",
                        $"Armaria couldn’t save the file to {added.Preview.Library.Name}. {ReasonMessage(added.Problem)} Nothing was added.");
                    break;
                default:
                    result = ApiProblems.Create(StatusCodes.Status500InternalServerError, "add-failed",
                        "The file couldn’t be added. The server’s log says why.");
                    break;
            }
        }
        return result;
    }

    private static IResult ToProblem(UploadPreviewStatus status)
    {
        IResult result;
        switch (status)
        {
            case UploadPreviewStatus.Incomplete:
                result = ApiProblems.Create(StatusCodes.Status409Conflict, "upload-incomplete", "The file hasn’t fully arrived yet.");
                break;
            case UploadPreviewStatus.BookNotFound:
                result = ApiProblems.Create(StatusCodes.Status404NotFound, "book-not-found", "That book isn’t in this library.");
                break;
            case UploadPreviewStatus.InvalidFields:
                result = InvalidFields();
                break;
            default:
                result = ApiProblems.NotFound();
                break;
        }
        return result;
    }

    // GET /api/uploads/v1/{id}/cover - the file's own cover as a small JPEG, once it has been
    // previewed. Book content, so signed in and never cached publicly.
    public static IResult GetUploadCover(string id, IUploadPlacementService placement, CurrentSession current, HttpContext context)
    {
        UploadCover cover = placement.GetCover(current.User, id);
        IResult result = ApiProblems.NotFound();
        if (cover != null)
        {
            context.Response.Headers.CacheControl = "private, no-store";
            result = Results.Bytes(cover.Jpeg, "image/jpeg");
        }
        return result;
    }

    private static IResult InvalidFields()
    {
        return ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-fields",
            "A name is too long, there are too many of them, or the kind isn’t volume, chapter, issue or none.");
    }

    // Null when the kind isn't one of the four.
    private static UploadFields ToFields(UploadFieldsRequest request)
    {
        UploadFields fields = new UploadFields
        {
            Title = request.Title,
            Authors = request.Authors ?? new List<string>(),
            Edition = request.Edition,
            ComicSeries = request.ComicSeries,
            Number = request.Number,
        };
        foreach (SeriesRequest series in request.Series ?? new List<SeriesRequest>())
        {
            fields.Series.Add(series == null ? null : new SeriesEdit { Name = series.Name, Position = series.Position });
        }
        switch ((request.Kind ?? "").Trim().ToLowerInvariant())
        {
            case "volume":
                fields.Kind = UploadComicKind.Volume;
                break;
            case "chapter":
                fields.Kind = UploadComicKind.Chapter;
                break;
            case "issue":
                fields.Kind = UploadComicKind.Issue;
                break;
            case "":
            case "none":
                fields.Kind = UploadComicKind.None;
                break;
            default:
                fields = null;
                break;
        }
        return fields;
    }

    private static UploadPreviewResponse ToResponse(UploadPreview preview)
    {
        UploadPlan plan = preview.Plan;
        UploadCover cover = preview.Upload.Cover;
        UploadPreviewResponse response = new UploadPreviewResponse
        {
            Format = preview.Format?.ToString().ToLowerInvariant(),
            Cover = cover == null
                ? null
                : new UploadCoverResponse { Url = $"/api/uploads/v1/{preview.Upload.Id}/cover", Width = cover.Width, Height = cover.Height },
            Fields = new UploadFieldsResponse
            {
                Title = preview.Fields.Title,
                Authors = preview.Fields.Authors,
                Series = new List<UploadSeriesResponse>(),
                Edition = preview.Fields.Edition,
                ComicSeries = preview.Fields.ComicSeries,
                Kind = preview.Fields.Kind.ToString().ToLowerInvariant(),
                Number = preview.Fields.Number,
            },
            Outcome = new UploadOutcomeResponse
            {
                Kind = plan.Outcome.ToString().ToLowerInvariant(),
                Code = plan.Code,
                Title = plan.Title,
                Detail = plan.Detail,
                Path = plan.RelativePath,
                NeedsEdition = plan.NeedsEdition,
                Book = plan.BookId == null ? null : new UploadBookResponse { Id = plan.BookId.Value, Title = plan.BookTitle },
            },
        };
        foreach (SeriesEdit series in preview.Fields.Series)
        {
            response.Fields.Series.Add(new UploadSeriesResponse { Name = series.Name, Position = series.Position });
        }
        return response;
    }

    private static UploadResponse ToResponse(StagedUpload upload)
    {
        return new UploadResponse
        {
            Id = upload.Id,
            LibraryId = upload.LibraryId,
            FileName = upload.FileName,
            Size = upload.Size,
            Received = upload.Received,
            PieceSize = UploadService.PieceBytes,
        };
    }

    private static string ReasonCode(WriteProblem problem)
    {
        string code;
        switch (problem)
        {
            case WriteProblem.ReadOnly:
                code = "read-only";
                break;
            case WriteProblem.NotAllowed:
                code = "not-allowed";
                break;
            case WriteProblem.Full:
                code = "full";
                break;
            case WriteProblem.Missing:
                code = "missing";
                break;
            case WriteProblem.Empty:
                code = "empty";
                break;
            default:
                code = "failed";
                break;
        }
        return code;
    }

    // Why files can't be added to the library, for the person uploading. The folder's path
    // and the system's own words are in the server's log, for whoever runs it.
    private static string ReasonMessage(WriteProblem problem)
    {
        string message;
        switch (problem)
        {
            case WriteProblem.ReadOnly:
                message = "Its folder is read-only. Whoever runs this server can change that where the folder is mounted.";
                break;
            case WriteProblem.NotAllowed:
                message = "Armaria isn’t allowed to write to its folder. Whoever runs this server can change the folder’s permissions.";
                break;
            case WriteProblem.Full:
                message = "There’s no room left where its folder is.";
                break;
            case WriteProblem.Missing:
                message = "Its folder can’t be reached right now.";
                break;
            case WriteProblem.Empty:
                message = "Its folder is empty, but the library has books, so its share may not be mounted. "
                    + "Whoever runs this server can check that, or force a scan if the folder is meant to be empty.";
                break;
            default:
                message = "Its folder couldn’t be written to. The server’s log says why.";
                break;
        }
        return message;
    }

    private static IResult ToProblem(UploadResult outcome)
    {
        IResult result;
        switch (outcome.Status)
        {
            case UploadStatus.NotFound:
                result = ApiProblems.NotFound();
                break;
            case UploadStatus.InvalidFileName:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-file-name", "That file’s name can’t be used.");
                break;
            case UploadStatus.WrongFormat:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "wrong-format", outcome.Detail);
                break;
            case UploadStatus.InvalidSize:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-size",
                    $"A file can be up to {UploadService.MaxFileBytes / (1024 * 1024 * 1024)} GB, and can’t be empty.");
                break;
            case UploadStatus.WrongOffset:
                result = ApiProblems.Create(StatusCodes.Status409Conflict, "wrong-offset", "That piece doesn’t start where the last one ended.");
                break;
            case UploadStatus.PieceTooLarge:
                result = ApiProblems.Create(StatusCodes.Status413PayloadTooLarge, "piece-too-large",
                    $"A piece can be up to {UploadService.PieceBytes / (1024 * 1024)} MB, and can’t run past the file’s size.");
                break;
            default:
                result = ApiProblems.Create(StatusCodes.Status409Conflict, "library-not-writable",
                    "Armaria can’t add files to this library. " + ReasonMessage(outcome.Problem));
                break;
        }
        return result;
    }
}

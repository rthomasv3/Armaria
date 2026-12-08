using System.Collections.Generic;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.V1;

// Reading progress, under the book it belongs to.
// Positions are per edition, status per book. Every change returns the book's whole reading
// state and sends the user a progress hint.
public static class ProgressEndpoints
{
    public static void MapProgressEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/books/v1/{id:long}");
        group.MapGet("/progress", GetProgress);
        group.MapPut("/editions/{editionId:long}/progress", SavePosition);
        group.MapPut("/status", SetStatus);
        group.MapPost("/start-over", StartOver);
        group.MapPut("/files/{fileId:long}/resources", SaveResources);
    }

    // GET /api/books/v1/{id}/progress - status and a position per edition read. An untouched
    // book is "unread" with no positions.
    public static IResult GetProgress(long id, IProgressService progress, CurrentSession current)
    {
        BookProgressData data = progress.GetProgress(id, current.User);
        return data == null ? ApiProblems.NotFound() : Results.Ok(ToResponse(data));
    }

    // PUT /api/books/v1/{id}/editions/{editionId}/progress - a reading action's position.
    public static IResult SavePosition(long id, long editionId, SavePositionRequest request, IProgressService progress,
        CurrentSession current)
    {
        PositionEdit edit = new PositionEdit
        {
            FileId = request.FileId,
            ResourceIndex = request.ResourceIndex,
            Progression = request.Progression,
            AnchorKind = ParseAnchorKind(request.AnchorKind),
            Anchor = request.Anchor,
            TextLength = request.TextLength,
            CharsPerMinute = request.ReadingSpeed?.CharsPerMinute,
            SpeedMinutes = request.ReadingSpeed?.Minutes,
            Time = TimeOf(request.At, request.SentAt),
        };
        return ToResult(progress.SavePosition(id, editionId, current.User, current.Device, edit));
    }

    // PUT /api/books/v1/{id}/status - Mark as finished (also the reader paging past the end)
    // or Mark as unread (clears the positions in every edition).
    public static IResult SetStatus(long id, SetReadingStatusRequest request, IProgressService progress, CurrentSession current)
    {
        IResult result;
        if (request.Status == "finished" || request.Status == "unread")
        {
            ReadingStatus status = request.Status == "finished" ? ReadingStatus.Finished : ReadingStatus.Unread;
            result = ToResult(progress.SetStatus(id, current.User, status, TimeOf(request.At, request.SentAt)));
        }
        else
        {
            result = Invalid("invalid-status", "The status can be set to finished or unread; reading makes a book in progress.");
        }
        return result;
    }

    // POST /api/books/v1/{id}/start-over - back to the start of an edition, in progress again.
    public static IResult StartOver(long id, StartOverRequest request, IProgressService progress, CurrentSession current)
    {
        return ToResult(progress.StartOver(id, current.User, current.Device, request.EditionId, TimeOf(request.At, request.SentAt)));
    }

    // PUT /api/books/v1/{id}/files/{fileId}/resources - a MOBI/AZW3 file's section sizes, on
    // its first open. 204; the total progression fills in on the next position write.
    public static IResult SaveResources(long id, long fileId, SaveResourcesRequest request, IProgressService progress,
        CurrentSession current)
    {
        IResult result;
        switch (progress.SaveResources(id, fileId, current.User, request.Sizes))
        {
            case ProgressStatus.Success:
                result = Results.NoContent();
                break;
            case ProgressStatus.NotSectioned:
                result = Invalid("not-sectioned", "Only MOBI and AZW3 files report their sections.");
                break;
            case ProgressStatus.InvalidSizes:
                result = Invalid("invalid-sizes", $"Send 1 to {ProgressService.MaxSections:N0} section sizes, none negative.");
                break;
            case ProgressStatus.ResourcesDiffer:
                result = ApiProblems.Create(StatusCodes.Status409Conflict, "resources-differ",
                    "This file already has a different section list.");
                break;
            default:
                result = ApiProblems.NotFound();
                break;
        }
        return result;
    }

    internal static BookProgressResponse ToResponse(BookProgressData data)
    {
        ReadingStatus status = data.State?.Status ?? ReadingStatus.Unread;
        BookProgressResponse response = new BookProgressResponse
        {
            Status = ProgressRepository.StatusToDbValue(status),
            StartedAt = data.State?.StartedAt,
            FinishedAt = status == ReadingStatus.Finished ? data.State.ChangedAt : null,
            Positions = new List<PositionResponse>(),
            ReadingSpeed = data.Speed == null
                ? null
                : new ReadingSpeedResponse { CharsPerMinute = data.Speed.CharsPerMinute, Minutes = data.Speed.Minutes },
        };
        foreach (PositionData position in data.Positions)
        {
            response.Positions.Add(new PositionResponse
            {
                EditionId = position.EditionId,
                FileId = position.FileId,
                ResourceIndex = position.ResourceIndex,
                Progression = position.Progression,
                TotalProgression = position.TotalProgression,
                AnchorKind = ProgressRepository.AnchorKindToDbValue(position.AnchorKind),
                Anchor = position.Anchor,
                ReadAt = position.ReadAt,
                Device = position.DeviceName,
                MinutesLeft = ReadingTime.MinutesLeft(position.TotalProgression, position.TextLength, data.Speed),
            });
        }
        return response;
    }

    // A change queued offline carries when it happened and when it was sent, both by the
    // device's clock; online ones carry neither.
    private static DeviceTime TimeOf(long? at, long? sentAt)
    {
        return at == null && sentAt == null ? null : new DeviceTime { At = at, SentAt = sentAt };
    }

    private static AnchorKind? ParseAnchorKind(string value)
    {
        return value switch
        {
            "none" => AnchorKind.None,
            "cfi" => AnchorKind.Cfi,
            "koreader_xpointer" => AnchorKind.KoReaderXPointer,
            _ => null,
        };
    }

    private static IResult ToResult(ProgressResult outcome)
    {
        IResult result;
        switch (outcome.Status)
        {
            case ProgressStatus.Success:
                result = Results.Ok(ToResponse(outcome.Progress));
                break;
            case ProgressStatus.InvalidFile:
                result = Invalid("invalid-file", "That file isn't one of this edition's files.");
                break;
            case ProgressStatus.InvalidPosition:
                result = Invalid("invalid-position",
                    "The resource index must be within the file, and the progression between 0 and 1 (0 on a page).");
                break;
            case ProgressStatus.InvalidAnchor:
                result = Invalid("invalid-anchor", "The anchor kind is none (no anchor) or cfi (an epubcfi(...) for books, not pages).");
                break;
            case ProgressStatus.InvalidTextLength:
                result = Invalid("invalid-text-length",
                    $"The text length is for books and PDFs (not comics), from 1 to {ReadingTime.MaxTextLength:N0} characters.");
                break;
            case ProgressStatus.InvalidSpeed:
                result = Invalid("invalid-speed",
                    $"The reading speed needs both charsPerMinute ({ReadingTime.MinCharsPerMinute:N0} to {ReadingTime.MaxCharsPerMinute:N0}) and minutes (0 or more).");
                break;
            case ProgressStatus.InvalidTime:
                result = Invalid("invalid-time",
                    "A change queued offline sends both at and sentAt (Unix milliseconds by the device's clock), with at no later than sentAt.");
                break;
            case ProgressStatus.InvalidStatus:
                result = Invalid("invalid-status", "The status can be set to finished or unread; reading makes a book in progress.");
                break;
            case ProgressStatus.Stale:
                result = ApiProblems.Create(StatusCodes.Status409Conflict, "stale",
                    "Newer reading is already saved for this book.");
                break;
            default:
                result = ApiProblems.NotFound();
                break;
        }
        return result;
    }

    private static IResult Invalid(string code, string detail)
    {
        return ApiProblems.Create(StatusCodes.Status400BadRequest, code, detail);
    }
}

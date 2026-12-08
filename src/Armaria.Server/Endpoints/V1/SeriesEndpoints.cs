using System.Collections.Generic;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services.Models;
using Armaria.Server.Services.Abstractions;

namespace Armaria.Server.Endpoints.V1;

public static class SeriesEndpoints
{
    public static void MapSeriesEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/series/v1");
        group.MapGet("/{id:long}", GetSeries);
        group.MapPut("/{id:long}/editions/{seriesEditionId:long}", SetReadingDirection).RequirePermission(Permission.EditMetadata);
    }

    // GET /api/series/v1/{id} - a series page's header, counting same-named series in
    // other libraries too. 404 when the user can see none of its books.
    // A series in a Comics library also has `comic`: its series editions and books.
    public static IResult GetSeries(long id, IBookService books, IComicService comics, CurrentSession current)
    {
        IResult result;
        ComicSeriesDetailsData comic = comics.GetSeries(id, current.User);
        SeriesSummaryData series = comic == null ? books.GetSeries(id, current.User) : null;
        if (comic != null)
        {
            List<PersonResponse> authors = new List<PersonResponse>();
            foreach (PersonRefData author in comic.Authors)
            {
                authors.Add(new PersonResponse { Id = author.Id, Name = author.Name });
            }
            int count = 0;
            foreach (ComicSeriesEditionData edition in comic.Editions)
            {
                count += edition.Books.Count;
            }
            result = Results.Ok(new SeriesResponse
            {
                Id = comic.Id,
                Name = comic.Name,
                BookCount = count,
                Authors = authors,
                Comic = ComicMapping.ToSeries(comic),
            });
        }
        else if (series == null)
        {
            result = ApiProblems.NotFound();
        }
        else
        {
            List<PersonResponse> authors = new List<PersonResponse>();
            foreach (PersonRefData author in series.Authors)
            {
                authors.Add(new PersonResponse { Id = author.Id, Name = author.Name });
            }
            result = Results.Ok(new SeriesResponse { Id = series.Id, Name = series.Name, BookCount = series.BookCount, Authors = authors });
        }
        return result;
    }

    // PUT /api/series/v1/{id}/editions/{seriesEditionId} - { readingDirection } sets a comic
    // series edition's reading direction ("ltr", "rtl", "vertical"; null clears it).
    // Returns the series.
    public static IResult SetReadingDirection(long id, long seriesEditionId, SetReadingDirectionRequest request, IBookService books,
        IComicService comics, CurrentSession current)
    {
        IResult result;
        if (!ComicMapping.TryParseDirection(request.ReadingDirection, out ReadingDirection? direction))
        {
            result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-direction", "readingDirection must be ltr, rtl, vertical or null.");
        }
        else if (!comics.SetReadingDirection(id, seriesEditionId, direction, current.User))
        {
            result = ApiProblems.NotFound();
        }
        else
        {
            result = GetSeries(id, books, comics, current);
        }
        return result;
    }
}

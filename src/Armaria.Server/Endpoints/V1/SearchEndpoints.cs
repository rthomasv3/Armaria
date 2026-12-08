using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;
using Armaria.Server.Services.Search;

namespace Armaria.Server.Endpoints.V1;

public static class SearchEndpoints
{
    public const int MaxQueryLength = 200;
    private const int DefaultLimit = 50;

    public static void MapSearchEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/search/v1");
        group.MapGet("", Search);
    }

    // GET /api/search/v1?q=&kinds=&offset=&limit= - books, authors and series whose title or
    // name contains q as a phrase, in every library the user can see: the total and one
    // slice. Blank q finds nothing. See SearchRequest.
    public static IResult Search([AsParameters] SearchRequest request, ISearchService search, CurrentSession current)
    {
        IResult result;
        SearchKinds kinds = ParseKinds(request.Kinds, out bool kindsValid);
        int offset = request.Offset ?? 0;
        int limit = request.Limit ?? DefaultLimit;
        string problem = null;
        if (request.Q != null && request.Q.Length > MaxQueryLength)
        {
            problem = $"q must be at most {MaxQueryLength} characters.";
        }
        else if (!kindsValid)
        {
            problem = "kinds must be books, authors and/or series, comma-separated.";
        }
        else if (offset < 0 || limit < 1 || limit > SearchService.MaxLimit)
        {
            problem = $"offset must be 0 or more, and limit 1 to {SearchService.MaxLimit}.";
        }

        if (problem != null)
        {
            result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-query", problem);
        }
        else
        {
            SearchPageData page = search.Search(new SearchQuery { Text = request.Q, Kinds = kinds, Offset = offset, Limit = limit }, current.User);
            List<SearchResultResponse> results = new List<SearchResultResponse>();
            foreach (SearchHitData hit in page.Hits)
            {
                results.Add(ToResponse(hit));
            }
            result = Results.Ok(new SearchResponse { Total = page.Total, Results = results });
        }
        return result;
    }

    internal static SearchKinds ParseKinds(string text, out bool valid)
    {
        valid = true;
        if (string.IsNullOrWhiteSpace(text))
        {
            return SearchKinds.All;
        }
        SearchKinds kinds = SearchKinds.None;
        foreach (string part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (part.ToLowerInvariant())
            {
                case "books":
                    kinds |= SearchKinds.Books;
                    break;
                case "authors":
                    kinds |= SearchKinds.Authors;
                    break;
                case "series":
                    kinds |= SearchKinds.Series;
                    break;
                default:
                    valid = false;
                    break;
            }
        }
        return kinds;
    }

    private static SearchResultResponse ToResponse(SearchHitData hit)
    {
        SearchResultResponse response = new SearchResultResponse
        {
            Kind = hit.Kind switch
            {
                SearchHitKind.Book => "book",
                SearchHitKind.Author => "author",
                _ => "series",
            },
            Id = hit.Id,
            Name = hit.Name,
            MatchField = hit.MatchField switch
            {
                SearchMatchField.Subtitle => "subtitle",
                SearchMatchField.SortName => "sortName",
                _ => "name",
            },
            MatchStart = hit.MatchStart,
            MatchLength = hit.MatchLength,
            Subtitle = hit.Subtitle,
            SortName = hit.SortName,
        };
        if (hit.Kind == SearchHitKind.Book)
        {
            BookSummaryData book = hit.Book;
            response.CoverUrl = book.CoverPublicId == null ? null : CoverEndpoints.Url(book.CoverPublicId, CoverSize.Small);
            response.CoverWidth = book.CoverPublicId == null ? null : book.CoverWidth;
            response.CoverHeight = book.CoverPublicId == null ? null : book.CoverHeight;
            response.Authors = new List<string>(book.Authors);
        }
        else
        {
            response.BookCount = hit.BookCount;
            if (hit.Kind == SearchHitKind.Series)
            {
                response.Authors = hit.Authors.ConvertAll(person => person.Name);
            }
        }
        return response;
    }
}

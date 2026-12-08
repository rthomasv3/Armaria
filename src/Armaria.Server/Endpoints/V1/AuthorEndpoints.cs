using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Services.Abstractions;

namespace Armaria.Server.Endpoints.V1;

public static class AuthorEndpoints
{
    public static void MapAuthorEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/authors/v1");
        group.MapGet("/{id:long}", GetAuthor);
    }

    // GET /api/authors/v1/{id} - an author page's header, counted across every library.
    // 404 when the user can see none of their books.
    public static IResult GetAuthor(long id, IBookService books, CurrentSession current)
    {
        PersonSummaryData author = books.GetAuthor(id, current.User);
        IResult result = author == null
            ? ApiProblems.NotFound()
            : Results.Ok(new AuthorResponse { Id = author.Id, Name = author.Name, BookCount = author.BookCount });
        return result;
    }
}

using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Armaria.Server.DataAccess.Data;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.V1.Requests;
using Armaria.Server.Endpoints.V1.Responses;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Services;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.V1;

// Users as a resource. "current" is the signed-in user (changing your own password); the
// rest is admins managing users (Settings -> Users).
public static class UserEndpoints
{
    public static void MapUserEndpoints(this WebApplication app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/users/v1");
        // Rate-limited like sign-in: a stolen session mustn't be a fast way to guess the
        // current password.
        group.MapPut("/current/password", ChangePassword).RequireRateLimiting(RateLimits.SignIn);
        group.MapGet("", ListUsers).RequirePermission(Permission.ManageUsers);
        group.MapPost("", AddUser).RequirePermission(Permission.ManageUsers);
        group.MapGet("/{id:long}", GetUser).RequirePermission(Permission.ManageUsers);
        group.MapPut("/{id:long}", UpdateUser).RequirePermission(Permission.ManageUsers);
        group.MapPut("/{id:long}/password", ResetPassword).RequirePermission(Permission.ManageUsers);
        group.MapDelete("/{id:long}", DeleteUser).RequirePermission(Permission.ManageUsers);
    }

    // GET /api/users/v1 - every user, by username, with when they were last active.
    public static IResult ListUsers(IUserService users)
    {
        List<UserDetailsResponse> items = users.ListUsers().ConvertAll(ToResponse);
        return Results.Ok(new ListUsersResponse { Users = items });
    }

    // GET /api/users/v1/{id}
    public static IResult GetUser(long id, IUserService users)
    {
        UserSummaryData user = users.GetUser(id);
        return user == null ? ApiProblems.NotFound() : Results.Ok(ToResponse(user));
    }

    // POST /api/users/v1 {username, password, role, canUpload, allLibraries, libraryIds} - 201
    // with the new user. A library that doesn't exist: 400 invalid-library.
    public static IResult AddUser(AddUserRequest request, IUserService users, ILogService log, CurrentSession current)
    {
        IResult result;
        UserRole? role = ParseRole(request.Role);
        if (role == null)
        {
            result = InvalidRole();
        }
        else
        {
            UserResult outcome = users.AddUser(request.Username, request.Password, role.Value, request.CanUpload ?? false,
                request.AllLibraries ?? true, request.LibraryIds);
            if (outcome.Status == UserStatus.Success)
            {
                log.Info($"{current.User.Username} added {RoleName(outcome.User.Role)} {outcome.User.Username}");
                result = Results.Created($"/api/users/v1/{outcome.User.Id}", ToResponse(outcome.User));
            }
            else
            {
                result = ToProblem(outcome.Status);
            }
        }
        return result;
    }

    // PUT /api/users/v1/{id} {username, role, canUpload, allLibraries, libraryIds} - renames and
    // sets the role; the upload switch, the library switch and the ticked libraries each
    // change only when given. An admin can rename themselves but not change their own role
    // (409 own-account). A library that doesn't exist: 400 invalid-library.
    public static IResult UpdateUser(long id, UpdateUserRequest request, IUserService users, ILogService log, CurrentSession current)
    {
        IResult result;
        UserRole? role = ParseRole(request.Role);
        UserSummaryData before = role == null ? null : users.GetUser(id);
        if (role == null)
        {
            result = InvalidRole();
        }
        else
        {
            UserResult outcome = users.UpdateUser(current.User, id, request.Username, role.Value, request.CanUpload,
                request.AllLibraries, request.LibraryIds);
            if (outcome.Status == UserStatus.Success)
            {
                if (before.Username != outcome.User.Username)
                {
                    log.Info($"{current.User.Username} renamed {before.Username} to {outcome.User.Username}");
                }
                if (before.Role != outcome.User.Role)
                {
                    log.Info($"{current.User.Username} made {outcome.User.Username} {RoleName(outcome.User.Role)}");
                }
                if (before.CanUpload != outcome.User.CanUpload)
                {
                    log.Info(outcome.User.CanUpload
                        ? $"{current.User.Username} let {outcome.User.Username} upload"
                        : $"{current.User.Username} stopped {outcome.User.Username} uploading");
                }
                if (before.AllLibraries != outcome.User.AllLibraries || !before.LibraryIds.SequenceEqual(outcome.User.LibraryIds))
                {
                    log.Info(outcome.User.AllLibraries
                        ? $"{current.User.Username} let {outcome.User.Username} see every library"
                        : $"{current.User.Username} limited {outcome.User.Username} to {outcome.User.LibraryIds.Count} of the libraries");
                }
                result = Results.Ok(ToResponse(outcome.User));
            }
            else
            {
                result = ToProblem(outcome.Status);
            }
        }
        return result;
    }

    // PUT /api/users/v1/{id}/password {password} - 204. Signs the user out everywhere; their
    // device passwords stay. Not for your own account (Account's Change password asks for
    // the current one): 409 own-account. The password is never logged.
    public static IResult ResetPassword(long id, ResetPasswordRequest request, IUserService users, ILogService log, CurrentSession current)
    {
        IResult result;
        UserResult outcome = users.ResetPassword(current.User, id, request.Password, out int signedOut);
        if (outcome.Status == UserStatus.Success)
        {
            log.Info($"{current.User.Username} reset {outcome.User.Username}'s password; {signedOut} session(s) signed out");
            result = Results.NoContent();
        }
        else
        {
            result = ToProblem(outcome.Status);
        }
        return result;
    }

    // DELETE /api/users/v1/{id} - 204. Their sessions, devices, progress, bookmarks and
    // reading settings go with them. Never yourself: 409 own-account.
    public static IResult DeleteUser(long id, IUserService users, ILogService log, CurrentSession current)
    {
        UserSummaryData user = users.GetUser(id);
        UserStatus status = users.DeleteUser(current.User, id);
        if (status == UserStatus.Success)
        {
            log.Info($"{current.User.Username} deleted user {user.Username}");
        }
        IResult result = status == UserStatus.Success ? Results.NoContent() : ToProblem(status);
        return result;
    }

    // PUT /api/users/v1/current/password {currentPassword, newPassword} - 204. Ends every
    // other session. A wrong current password is a 400, never a 401: the app reads 401
    // as "your session ended".
    public static IResult ChangePassword(ChangePasswordRequest request, IAccountService accounts, ILogService log, CurrentSession current)
    {
        IResult result;
        PasswordChangeStatus status = accounts.ChangePassword(current.User, current.Session.Id, request.CurrentPassword,
            request.NewPassword, out int signedOut);
        switch (status)
        {
            case PasswordChangeStatus.Success:
                log.Info($"{current.User.Username} changed their password; {signedOut} other session(s) signed out");
                result = Results.NoContent();
                break;
            case PasswordChangeStatus.WrongPassword:
                log.Warn($"{current.User.Username} gave a wrong current password while changing it");
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "wrong-password", "That isn't your current password.");
                break;
            default:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-password",
                    $"A password needs {AccountRules.MinPasswordLength} to {AccountRules.MaxPasswordLength:N0} characters.");
                break;
        }
        return result;
    }

    private static UserDetailsResponse ToResponse(UserSummaryData user)
    {
        return new UserDetailsResponse
        {
            Id = user.Id,
            Username = user.Username,
            Role = RoleName(user.Role),
            CanUpload = user.CanUpload,
            CreatedAt = user.CreatedAt,
            LastActiveAt = user.LastActiveAt,
            EReaders = user.EReaders,
            AllLibraries = user.AllLibraries,
            LibraryIds = user.LibraryIds,
        };
    }

    private static UserRole? ParseRole(string role)
    {
        UserRole? parsed = null;
        if (role == "admin")
        {
            parsed = UserRole.Admin;
        }
        else if (role == "user")
        {
            parsed = UserRole.User;
        }
        return parsed;
    }

    private static string RoleName(UserRole role)
    {
        return role == UserRole.Admin ? "admin" : "user";
    }

    private static IResult InvalidRole()
    {
        return ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-role", "The role must be \"admin\" or \"user\".");
    }

    private static IResult ToProblem(UserStatus status)
    {
        IResult result;
        switch (status)
        {
            case UserStatus.NotFound:
                result = ApiProblems.NotFound();
                break;
            case UserStatus.InvalidUsername:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-username",
                    $"Usernames need 1 to {AccountRules.MaxUsernameLength} characters.");
                break;
            case UserStatus.UsernameTaken:
                result = ApiProblems.Create(StatusCodes.Status409Conflict, "username-taken", "Another user already has that name.");
                break;
            case UserStatus.InvalidPassword:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-password",
                    $"A password needs {AccountRules.MinPasswordLength} to {AccountRules.MaxPasswordLength:N0} characters.");
                break;
            case UserStatus.OwnAccount:
                result = ApiProblems.Create(StatusCodes.Status409Conflict, "own-account",
                    "That’s your own account: another admin has to do this.");
                break;
            case UserStatus.InvalidLibrary:
                result = ApiProblems.Create(StatusCodes.Status400BadRequest, "invalid-library", "One of those libraries doesn’t exist.");
                break;
            default:
                result = ApiProblems.Create(StatusCodes.Status409Conflict, "last-admin", "There must always be at least one admin.");
                break;
        }
        return result;
    }
}

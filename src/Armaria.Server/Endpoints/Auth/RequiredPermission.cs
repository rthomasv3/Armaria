using Microsoft.AspNetCore.Builder;
using Armaria.Server.Services.Models;

namespace Armaria.Server.Endpoints.Auth;

// Endpoint metadata: the permission a request needs. Enforced by
// SessionAuthenticationMiddleware right after the session check.
public sealed class RequiredPermission
{
    public Permission Permission { get; }

    public RequiredPermission(Permission permission)
    {
        Permission = permission;
    }
}

public static class RequiredPermissionExtensions
{
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, Permission permission)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.Add(endpoint => endpoint.Metadata.Add(new RequiredPermission(permission)));
        return builder;
    }
}

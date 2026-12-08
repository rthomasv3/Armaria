using Microsoft.AspNetCore.Builder;

namespace Armaria.Server.Endpoints.Auth;

// How a device protocol carries an e-reader's username and device password.
public enum DeviceCredentials
{
    // OPDS: HTTP Basic auth.
    Basic,
    // KOReader sync: x-auth-user and x-auth-key (the password's MD5).
    KoReader,
}

// Marks an endpoint group as a device protocol:
// DeviceAuthenticationMiddleware signs the e-reader in with a device password, and the app's
// session check leaves it alone, so an app session never opens it and a device password
// never opens the app API.
public sealed class DeviceProtocol
{
    public DeviceProtocol(DeviceCredentials credentials)
    {
        Credentials = credentials;
    }

    public DeviceCredentials Credentials { get; }
}

public static class DeviceProtocolExtensions
{
    public static TBuilder RequireDevicePassword<TBuilder>(this TBuilder builder, DeviceCredentials credentials)
        where TBuilder : IEndpointConventionBuilder
    {
        return builder.WithMetadata(new DeviceProtocol(credentials));
    }
}

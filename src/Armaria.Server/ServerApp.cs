using System;
using GaldrJson;
using GaldrJson.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Armaria.Server.DataAccess;
using Armaria.Server.DataAccess.Abstractions;
using Armaria.Server.Endpoints;
using Armaria.Server.Endpoints.Auth;
using Armaria.Server.Endpoints.KoSync;
using Armaria.Server.Endpoints.Opds;
using Armaria.Server.Endpoints.V1;
using Armaria.Server.Live;
using Armaria.Server.Logging;
using Armaria.Server.Logging.Abstractions;
using Armaria.Server.Metadata;
using Armaria.Server.Metadata.Abstractions;
using Armaria.Server.Metadata.OpenLibrary;
using Armaria.Server.Scanning;
using Armaria.Server.Services;
using Armaria.Server.Services.Abstractions;
using Armaria.Server.Services.Search;
using Armaria.Server.Storage;
using Armaria.Server.Storage.Abstractions;
using Armaria.Server.Updates;
using Armaria.Server.Updates.Abstractions;

namespace Armaria.Server;

// The whole app minus environment concerns (env vars, opening the database, Run), so
// integration tests can boot the real pipeline in-process on a random port.
public static class ServerApp
{
    // configureServices runs after every registration, so integration tests can replace a
    // service (e.g. the metadata source, so they never reach Open Library).
    public static WebApplication Create(ServerConfig config, ConnectionManager connectionManager, ILogService log, string[] args,
        Action<IServiceCollection> configureServices = null)
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(args);

        // ASP.NET's own messages go through our log instead of its console logger. The
        // provider applies the levels; Debug here only stops the framework pre-filtering.
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Debug);
        builder.Logging.AddProvider(new FrameworkLoggerProvider(log));
        GaldrJsonOptions jsonOptions = new GaldrJsonOptions
        {
            PropertyNamingPolicy = PropertyNamingPolicy.CamelCase,
        };
        builder.Services.AddGaldrJson(jsonOptions);

        // Problem responses, ours and the framework's (a malformed JSON body, say), all go
        // through ProblemJsonWriter. Registered before AddProblemDetails so it's tried first.
        builder.Services.AddSingleton<IProblemDetailsWriter>(new ProblemJsonWriter(jsonOptions));
        builder.Services.AddProblemDetails();
        builder.Services.AddArmariaRateLimits();

        builder.Services.AddSingleton(config);
        builder.Services.AddSingleton(log);
        builder.Services.AddSingleton(connectionManager);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<IFileSystem, FileSystem>();

        // Data access
        builder.Services.AddSingleton<ILibraryRepository, LibraryRepository>();
        builder.Services.AddSingleton<IUserRepository, UserRepository>();
        builder.Services.AddSingleton<IDeviceRepository, DeviceRepository>();
        builder.Services.AddSingleton<ISessionRepository, SessionRepository>();
        builder.Services.AddSingleton<IImportRepository, ImportRepository>();
        builder.Services.AddSingleton<IBookRepository, BookRepository>();
        builder.Services.AddSingleton<IComicRepository, ComicRepository>();
        builder.Services.AddSingleton<IScanRepository, ScanRepository>();
        builder.Services.AddSingleton<ICoverRepository, CoverRepository>();
        builder.Services.AddSingleton<ILookupRepository, LookupRepository>();
        builder.Services.AddSingleton<IMetadataRepository, MetadataRepository>();
        builder.Services.AddSingleton<ISearchRepository, SearchRepository>();
        builder.Services.AddSingleton<IProgressRepository, ProgressRepository>();
        builder.Services.AddSingleton<IBookmarkRepository, BookmarkRepository>();
        builder.Services.AddSingleton<IReadingSettingsRepository, ReadingSettingsRepository>();
        builder.Services.AddSingleton<IDictionaryRepository, DictionaryRepository>();
        builder.Services.AddSingleton<IKoSyncRepository, KoSyncRepository>();
        builder.Services.AddSingleton<IUploadRepository, UploadRepository>();

        // Services
        builder.Services.AddSingleton<IPasswordHasher>(new PasswordHasher(PasswordHasher.DefaultIterations));
        builder.Services.AddSingleton<ISessionService, SessionService>();
        builder.Services.AddSingleton<IAccountService, AccountService>();
        builder.Services.AddSingleton<IUserService, UserService>();
        builder.Services.AddSingleton<IDeviceService, DeviceService>();
        builder.Services.AddSingleton<IDeviceSignInService, DeviceSignInService>();
        builder.Services.AddSingleton<ISetupService, SetupService>();
        builder.Services.AddSingleton<IPermissionService, PermissionService>();
        builder.Services.AddSingleton<IUploadService, UploadService>();
        builder.Services.AddSingleton<IUploadPlacementService, UploadPlacementService>();
        builder.Services.AddSingleton<ILibraryService, LibraryService>();
        builder.Services.AddSingleton<ICoverService, CoverService>();
        builder.Services.AddSingleton<CoverWorker>();
        builder.Services.AddSingleton<ICoverQueue>(services => services.GetRequiredService<CoverWorker>());
        builder.Services.AddHostedService(services => services.GetRequiredService<CoverWorker>());
        builder.Services.AddSingleton<IImportService, ImportService>();
        builder.Services.AddSingleton<IBookService, BookService>();
        builder.Services.AddSingleton<ISearchService, SearchService>();
        builder.Services.AddSingleton<IMetadataService, MetadataService>();
        builder.Services.AddSingleton<IIdentifyService, IdentifyService>();
        builder.Services.AddSingleton<ICoverPickerService, CoverPickerService>();
        builder.Services.AddSingleton<ILogFileService, LogFileService>();
        builder.Services.AddSingleton<IClientErrorService, ClientErrorService>();
        builder.Services.AddSingleton<IProgressService, ProgressService>();
        builder.Services.AddSingleton<IBookmarkService, BookmarkService>();
        builder.Services.AddSingleton<IReadingSettingsService, ReadingSettingsService>();
        builder.Services.AddSingleton<IDictionaryService, DictionaryService>();
        builder.Services.AddSingleton<IComicPageService, ComicPageService>();
        builder.Services.AddSingleton<IComicService, ComicService>();
        builder.Services.AddSingleton<IKoSyncService, KoSyncService>();
        builder.Services.AddSingleton<IKoReaderConverter, KoReaderConverter>();

        // Live updates: the hint WebSocket's connections.
        builder.Services.AddSingleton<LiveHub>();
        builder.Services.AddSingleton<ILiveHints>(services => services.GetRequiredService<LiveHub>());

        // Scanning
        builder.Services.AddSingleton<ScanProblemLog>();
        builder.Services.AddSingleton<ILibraryScanner, LibraryScanner>();
        builder.Services.AddSingleton<ScanQueue>();
        builder.Services.AddSingleton<IScanQueue>(services => services.GetRequiredService<ScanQueue>());
        builder.Services.AddHostedService(services => services.GetRequiredService<ScanQueue>());
        builder.Services.AddSingleton<ScanScheduler>();
        builder.Services.AddSingleton<IChangeMonitor>(services => services.GetRequiredService<ScanScheduler>());
        builder.Services.AddHostedService(services => services.GetRequiredService<ScanScheduler>());

        // Metadata: one pacer for every Open Library request, at its documented limit.
        builder.Services.AddSingleton(new RequestPacer(RequestPacer.OpenLibraryInterval(config.ContactEmail), TimeProvider.System));
        builder.Services.AddSingleton<IMetadataSource>(services => new OpenLibrarySource(
            OpenLibrarySource.CreateHttpClient(), services.GetRequiredService<RequestPacer>(), config, log));
        builder.Services.AddSingleton<LookupWorker>();
        builder.Services.AddSingleton<ILookupQueue>(services => services.GetRequiredService<LookupWorker>());
        builder.Services.AddHostedService(services => services.GetRequiredService<LookupWorker>());

        // Updates: whether a newer release is out, asked at startup and once a day.
        builder.Services.AddSingleton<IReleaseSource>(_ => new GitHubReleaseSource(GitHubReleaseSource.CreateHttpClient()));
        builder.Services.AddSingleton(services => new UpdateChecker(
            services.GetRequiredService<IReleaseSource>(), config, log, TimeProvider.System, ServerVersion.Current));
        builder.Services.AddSingleton<IUpdateStatus>(services => services.GetRequiredService<UpdateChecker>());
        builder.Services.AddHostedService(services => services.GetRequiredService<UpdateChecker>());

        configureServices?.Invoke(builder.Services);

        WebApplication app = builder.Build();

        // Order matters: static files (the built web app's assets) are public and served
        // first; everything after the session check needs a session unless AllowAnonymous.
        // Error responses with no body (a malformed JSON body, an unknown /api path, 429)
        // get a problem body from ProblemJsonWriter. A proxy's forwarded headers are read
        // first, so everything after sees the real visitor and scheme.
        app.UseForwardedHeaders(ProxyHeaders.Options());
        app.UseStatusCodePages();
        // pdf.js's data files (/pdfjs/: character maps and the standard fonts) have types the
        // default list doesn't know, and unknown types aren't served.
        FileExtensionContentTypeProvider types = new FileExtensionContentTypeProvider();
        types.Mappings[".bcmap"] = "application/octet-stream";
        types.Mappings[".pfb"] = "application/octet-stream";
        app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = types, OnPrepareResponse = SetWebAppCaching });
        app.UseRateLimiter();
        // Pings keep idle live-updates sockets open through proxies.
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });
        app.UseMiddleware<SessionAuthenticationMiddleware>();
        app.UseMiddleware<DeviceAuthenticationMiddleware>();

        // App API
        app.MapSetupEndpoints();
        app.MapSessionEndpoints();
        app.MapUserEndpoints();
        app.MapUploadEndpoints();
        app.MapDeviceEndpoints();
        app.MapAboutEndpoints();
        app.MapLibraryEndpoints();
        app.MapBookEndpoints();
        app.MapFileEndpoints();
        app.MapAuthorEndpoints();
        app.MapSeriesEndpoints();
        app.MapSearchEndpoints();
        app.MapBookCoverEndpoints();
        app.MapProgressEndpoints();
        app.MapBookmarkEndpoints();
        app.MapReadingSettingsEndpoints();
        app.MapDictionaryEndpoints();
        app.MapLogEndpoints();
        app.MapClientErrorEndpoints();
        app.MapLiveEndpoints();

        // Device protocols (device passwords, never app sessions).
        app.MapOpdsEndpoints();
        app.MapKoSyncEndpoints();

        // Cover images (public, cached forever).
        app.MapCoverEndpoints();

        // Unknown /api paths are a plain 404, never the web app's index.html. A normal
        // catch-all route (lowest precedence, so real API routes still win) - not
        // MapFallback(pattern, handler), whose pattern the AOT request delegate
        // generator dropped: it registered as '{*path:nonfile}' and swallowed the web app.
        app.Map("/api/{**path}", ApiNotFound).AllowAnonymous();
        // So are unknown paths under the device protocols.
        app.Map("/kosync/{**path}", ApiNotFound).AllowAnonymous();
        app.Map("/opds/{**path}", ApiNotFound).AllowAnonymous();

        // The web app's client-side routes all load index.html; it decides what to show.
        app.MapFallbackToFile("index.html", new StaticFileOptions { OnPrepareResponse = SetWebAppCaching }).AllowAnonymous();

        // After "Now listening on...", so the setup code is easy to find in the log.
        ISetupService setup = app.Services.GetRequiredService<ISetupService>();
        app.Lifetime.ApplicationStarted.Register(setup.AnnounceIfRequired);

        return app;
    }

    private static IResult ApiNotFound()
    {
        return Results.NotFound();
    }

    // How long the web app's files may be kept by browsers and by a proxy in front of the
    // server (a Cloudflare Tunnel caches .js files at its edge when the origin says nothing).
    // Files under /assets/ have a content hash in their names, so they never change: kept
    // for a year. Everything else (index.html, /sw.js, the manifest, icons, pdf.js's data
    // files) keeps its name across builds, so it's checked with the server every time (a
    // 304 when unchanged, thanks to the ETag). Without this, Cloudflare handed out a
    // service worker from an earlier deploy for hours, which installed as an "update" and
    // took devices back to the old app.
    private static void SetWebAppCaching(StaticFileResponseContext context)
    {
        bool hashed = context.Context.Request.Path.StartsWithSegments("/assets");
        context.Context.Response.Headers.CacheControl = hashed ? "public, max-age=31536000, immutable" : "no-cache";
    }
}

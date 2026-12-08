# syntax=docker/dockerfile:1

# The build's version (src/Directory.Build.props, src/Directory.Build.targets): the release
# workflow passes ARMARIA_RELEASE=true for "0.1.0"; any other build passes the commit it's
# made from as ARMARIA_COMMIT for "0.1.0+c8c425d" (the context has no .git to ask), else
# it's "0.1.0+local". The server and the web app get the same string.
ARG ARMARIA_COMMIT=
ARG ARMARIA_RELEASE=

# ---- 1. Web app: Vue + Vite build into the server's wwwroot ----------------------
FROM docker.io/library/node:24-alpine AS web
WORKDIR /source/src/Armaria.Web
# Dependencies first, so source edits don't re-run npm ci.
COPY src/Armaria.Web/package.json src/Armaria.Web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY src/Directory.Build.props ../
COPY src/Armaria.Web/ ./
# vite.config.js writes to ../Armaria.Server/wwwroot. The version arguments only here, so a
# new commit doesn't re-run npm ci.
ARG ARMARIA_COMMIT
ARG ARMARIA_RELEASE
RUN npm run build

# ---- 2. Server: Native AOT publish -------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
# Native AOT links with the platform toolchain. tzdata is only copied into the runtime
# image (below).
RUN apt-get update \
    && apt-get install -y --no-install-recommends clang zlib1g-dev tzdata \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /source
COPY Directory.Packages.props LICENSE.txt THIRD-PARTY-NOTICES.txt ./
COPY src/Directory.Build.props src/Directory.Build.targets src/
# Restore first (cached unless the project file changes).
COPY src/Armaria.Server/Armaria.Server.csproj src/Armaria.Server/
RUN dotnet restore src/Armaria.Server -r linux-x64
COPY src/Armaria.Server/ src/Armaria.Server/
COPY --from=web /source/src/Armaria.Server/wwwroot/ src/Armaria.Server/wwwroot/
# Debug symbols (~30 MB) and the static-asset manifest aren't needed at runtime. The version
# arguments only here, so a new commit reuses every layer above.
ARG ARMARIA_COMMIT
ARG ARMARIA_RELEASE
RUN dotnet publish src/Armaria.Server -c Release -r linux-x64 --no-restore -o /app \
    && rm -f /app/*.dbg /app/*.staticwebassets.endpoints.json \
    && mkdir /seed-data /seed-library

# ---- 3. Runtime: chiseled runtime-deps --------------------------------------------
# Only the native libraries an AOT binary links against (glibc, OpenSSL, zlib):
# no shell, no package manager, no ICU (InvariantGlobalization). Runs as the
# non-root app user (uid 1654). Sets ASPNETCORE_HTTP_PORTS=8080 and
# DOTNET_RUNNING_IN_CONTAINER=true (the server's cue to default to /data).
FROM mcr.microsoft.com/dotnet/runtime-deps:10.0-noble-chiseled
WORKDIR /app
COPY --from=build /app ./
# The time zone database, which chiseled images leave out: without it .NET silently
# treats every TZ as UTC, and log times should be in the admin's local time.
COPY --from=build /usr/share/zoneinfo /usr/share/zoneinfo
# Pre-created with app ownership so fresh named volumes are writable - there's
# no shell in this image to fix permissions at runtime.
COPY --from=build --chown=1654:1654 /seed-data /data
COPY --from=build --chown=1654:1654 /seed-library /library
VOLUME /data
EXPOSE 8080
ENTRYPOINT ["/app/Armaria.Server"]

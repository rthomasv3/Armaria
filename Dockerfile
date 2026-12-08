# syntax=docker/dockerfile:1

# The build's version (src/Directory.Build.props, src/Directory.Build.targets): the release
# workflow passes ARMARIA_RELEASE=true for "0.1.0"; any other build passes the commit it's
# made from as ARMARIA_COMMIT for "0.1.0+c8c425d" (the context has no .git to ask), else
# it's "0.1.0+local". The server and the web app get the same string.
ARG ARMARIA_COMMIT=
ARG ARMARIA_RELEASE=

# Images are built for linux/amd64 and linux/arm64, each on a machine of that architecture:
# Native AOT compiles for the machine it runs on (cross-compiling needs another toolchain,
# and emulating the other architecture makes the AOT step very slow).

# ---- 1. Web app: Vue + Vite build into the server's wwwroot ----------------------
# The same files for every architecture, so it always runs on the build machine's own.
FROM --platform=$BUILDPLATFORM docker.io/library/node:24-alpine AS web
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
# The .NET runtime identifier for the target architecture (linux-x64 or linux-arm64).
# TARGETARCH comes from the builder (BuildKit, Podman); without one, the machine's own.
ARG TARGETARCH
RUN case "${TARGETARCH:-$(dpkg --print-architecture)}" in \
        amd64) echo linux-x64 ;; \
        arm64) echo linux-arm64 ;; \
        *) echo "Unsupported architecture: ${TARGETARCH}" >&2; exit 1 ;; \
    esac > /rid
WORKDIR /source
COPY Directory.Packages.props LICENSE.txt THIRD-PARTY-NOTICES.txt ./
COPY src/Directory.Build.props src/Directory.Build.targets src/
# Restore first (cached unless the project file changes).
COPY src/Armaria.Server/Armaria.Server.csproj src/Armaria.Server/
RUN dotnet restore src/Armaria.Server -r "$(cat /rid)"
COPY src/Armaria.Server/ src/Armaria.Server/
COPY --from=web /source/src/Armaria.Server/wwwroot/ src/Armaria.Server/wwwroot/
# Debug symbols (~30 MB) and the static-asset manifest aren't needed at runtime. The version
# arguments only here, so a new commit reuses every layer above.
ARG ARMARIA_COMMIT
ARG ARMARIA_RELEASE
RUN dotnet publish src/Armaria.Server -c Release -r "$(cat /rid)" --no-restore -o /app \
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

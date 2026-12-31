FROM --platform=$BUILDPLATFORM node:22-bookworm-slim AS ui
WORKDIR /build
COPY package.json yarn.lock .yarnrc ./
RUN yarn install --frozen-lockfile --network-timeout 120000
COPY tsconfig.json ./
COPY frontend/ frontend/
RUN yarn run build --env production

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.405 AS backend
WORKDIR /build
COPY global.json .editorconfig ./
COPY Logo/64.png Logo/
COPY src/ src/
ARG RUNARR_VERSION
ARG TARGETARCH
# Runarr loads the Unix platform assembly dynamically.
RUN for project in NzbDrone.Console/Runarr.Console NzbDrone.Mono/Runarr.Mono; do \
        dotnet publish src/$project.csproj -c Release -f net10.0 -a "$TARGETARCH" \
            -p:RuntimeIdentifiers= -p:SolutionDir=/build/src/ -o /publish || exit 1; \
    done

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app/bin
# Stream probes require -/i and -max_redirects on both amd64 and arm64.
COPY --from=mwader/static-ffmpeg:9.1@sha256:d481fa999c4ef8e7ee66f6f139b4d1db79bde58922a788e60b9d7095593d812c /ffprobe /usr/local/bin/ffprobe
RUN apt-get update && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && install -d -o app -g app /config \
    && echo 'UpdateMethod=Docker' > /app/package_info
COPY --from=backend /publish/ ./
COPY --from=ui /build/_output/UI/ UI/
COPY LICENSE ./
USER $APP_UID
EXPOSE 9797
HEALTHCHECK --start-period=60s --timeout=5s CMD curl -fsS http://127.0.0.1:9797/ping || exit 1
ENTRYPOINT ["dotnet", "Runarr.dll", "-nobrowser", "-exitimmediately", "-data=/config"]

# Builds the caching server as a Native AOT binary and runs it on a chiseled Ubuntu image with no shell or package manager.
FROM mcr.microsoft.com/dotnet/sdk:11.0-resolute-aot@sha256:a0a791b4c4c8256cd3dcb83006c110222cfdd806fbce556604ccf8da02b24bff AS build
ARG TARGETARCH
WORKDIR /source
COPY .editorconfig stylecop.json ./
COPY src/ src/
# The build context has no .git folder, so MinVer cannot read a version from tags.
RUN dotnet publish src/GitLfs.CachingServer/GitLfs.CachingServer.csproj \
    --configuration Release \
    --framework net11.0 \
    --arch $TARGETARCH \
    --output /app \
    -p:MinVerSkip=true
# The runtime image has no shell, so the cache folder is created here and copied across with the app user as owner.
RUN mkdir /data

FROM mcr.microsoft.com/dotnet/runtime-deps:11.0-resolute-chiseled@sha256:84a3c075e0dac9556c0f49a46ecc196dba0289e5b29b4b2eb9a655d94495819b
WORKDIR /app
COPY --from=build /app/GitLfs.CachingServer /app/appsettings.json ./
COPY --from=build --chown=$APP_UID /data /data
ENV CachingServer__CacheDirectory=/data
VOLUME /data
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["/app/GitLfs.CachingServer"]

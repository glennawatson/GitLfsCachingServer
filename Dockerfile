# Builds the caching server as a Native AOT binary and runs it on a chiseled Ubuntu image with no shell or package manager.
FROM mcr.microsoft.com/dotnet/sdk:11.0-resolute-aot@sha256:547160aa4fcc8db1102b1e06d5765411a8b17ebc889db25da513428ad74b3bb7 AS build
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

FROM mcr.microsoft.com/dotnet/runtime-deps:11.0-resolute-chiseled@sha256:35afbb04b2c3bef1648e794eec329de7124c1bc492fcfd3e600dbd704e5e8f90
WORKDIR /app
COPY --from=build /app/GitLfs.CachingServer /app/appsettings.json ./
COPY --from=build --chown=$APP_UID /data /data
ENV CachingServer__CacheDirectory=/data
VOLUME /data
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["/app/GitLfs.CachingServer"]

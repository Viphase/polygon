FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Polygon/Polygon.csproj Polygon/
# Restore runs before Razor files are copied, so request Blazor assets explicitly.
RUN dotnet restore Polygon/Polygon.csproj -p:RequiresAspNetWebAssets=true
COPY Polygon/ Polygon/
RUN dotnet publish Polygon/Polygon.csproj -c Release --no-restore -o /out && test -s /out/wwwroot/_framework/blazor.web.js

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out/ .
USER $APP_UID
EXPOSE 10000
ENTRYPOINT ["sh", "-c", "exec dotnet Polygon.dll --urls http://0.0.0.0:${PORT:-10000}"]

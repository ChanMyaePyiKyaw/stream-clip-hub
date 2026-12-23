FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY StreamClip.Core/StreamClip.Core.csproj StreamClip.Core/
COPY StreamClip.Infrastructure/StreamClip.Infrastructure.csproj StreamClip.Infrastructure/
COPY StreamClip.Api/StreamClip.Api.csproj StreamClip.Api/
RUN dotnet restore StreamClip.Api/StreamClip.Api.csproj

COPY StreamClip.Core/ StreamClip.Core/
COPY StreamClip.Infrastructure/ StreamClip.Infrastructure/
COPY StreamClip.Api/ StreamClip.Api/
RUN dotnet publish StreamClip.Api/StreamClip.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_ENVIRONMENT=Production
ENV PORT=8080

COPY --from=build /app/publish .
RUN mkdir -p /app/local-storage

EXPOSE 8080
ENTRYPOINT ["sh", "-c", "exec dotnet StreamClip.Api.dll --urls http://0.0.0.0:${PORT:-8080}"]

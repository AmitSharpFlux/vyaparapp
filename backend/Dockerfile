# syntax=docker/dockerfile:1.7
# One Dockerfile, three targets:
#   docker build -f backend/Dockerfile --target api        -t vyapar-api        .
#   docker build -f backend/Dockerfile --target worker     -t vyapar-worker     .
#   docker build -f backend/Dockerfile --target migrations -t vyapar-migrations .
# (build context: the repository root)
# No configuration or secret is baked in: everything comes from environment variables at run time.

ARG DOTNET_VERSION=10.0

FROM mcr.microsoft.com/dotnet/sdk:${DOTNET_VERSION} AS build
WORKDIR /src
# global.json is not copied: it pins the local SDK patch band, the image brings its own .NET 10 SDK.
COPY backend/Directory.Build.props backend/Vyapar.sln ./
COPY backend/src/Vyapar.Domain/Vyapar.Domain.csproj src/Vyapar.Domain/
COPY backend/src/Vyapar.Application/Vyapar.Application.csproj src/Vyapar.Application/
COPY backend/src/Vyapar.Infrastructure/Vyapar.Infrastructure.csproj src/Vyapar.Infrastructure/
COPY backend/src/Vyapar.Api/Vyapar.Api.csproj src/Vyapar.Api/
COPY backend/src/Vyapar.Worker/Vyapar.Worker.csproj src/Vyapar.Worker/
RUN dotnet restore src/Vyapar.Api/Vyapar.Api.csproj && dotnet restore src/Vyapar.Worker/Vyapar.Worker.csproj
COPY backend/src/ src/
RUN dotnet publish src/Vyapar.Api/Vyapar.Api.csproj -c Release -o /out/api --no-restore /p:UseAppHost=false \
 && dotnet publish src/Vyapar.Worker/Vyapar.Worker.csproj -c Release -o /out/worker --no-restore /p:UseAppHost=false \
 && rm -f /out/api/appsettings.Development.json /out/worker/appsettings.Development.json

# EF Core migrations bundle: a single executable that applies pending migrations, run once per release.
FROM build AS migrations-build
RUN dotnet tool install --global dotnet-ef --version 10.0.* \
 && /root/.dotnet/tools/dotnet-ef migrations bundle --project src/Vyapar.Infrastructure --startup-project src/Vyapar.Api \
      --configuration Release --self-contained -r linux-x64 -o /out/efbundle --force \
 && /root/.dotnet/tools/dotnet-ef migrations script --idempotent --project src/Vyapar.Infrastructure --startup-project src/Vyapar.Api \
      --configuration Release -o /out/migrations.sql

FROM mcr.microsoft.com/dotnet/aspnet:${DOTNET_VERSION} AS api
WORKDIR /app
COPY --from=build /out/api ./
# Named volumes take the owner of the image folder, so the non-root app user can write local storage.
RUN mkdir -p /data/storage && chown -R $APP_UID /data
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_gcServer=1 \
    FileStorage__LocalRootPath=/data/storage
USER $APP_UID
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 \
  CMD bash -c 'exec 3<>/dev/tcp/127.0.0.1/8080 && printf "GET /health/live HTTP/1.0\r\nHost: localhost\r\n\r\n" >&3 && grep -q " 200 " <&3'
ENTRYPOINT ["dotnet", "Vyapar.Api.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:${DOTNET_VERSION} AS worker
WORKDIR /app
COPY --from=build /out/worker ./
RUN mkdir -p /data/storage && chown -R $APP_UID /data
ENV DOTNET_ENVIRONMENT=Production \
    FileStorage__LocalRootPath=/data/storage
USER $APP_UID
ENTRYPOINT ["dotnet", "Vyapar.Worker.dll"]

# Applies migrations (efbundle), then (re)creates the runtime role with grants (database/roles/create-app-role.sql).
FROM mcr.microsoft.com/dotnet/runtime-deps:${DOTNET_VERSION} AS migrations
RUN apt-get update && apt-get install -y --no-install-recommends postgresql-client && rm -rf /var/lib/apt/lists/*
WORKDIR /migrations
COPY --from=migrations-build /out/efbundle /out/migrations.sql ./
COPY deploy/migrate.sh ./migrate.sh
COPY database/roles/create-app-role.sql ./create-app-role.sql
RUN mkdir -p /backups && chown $APP_UID /backups
USER $APP_UID
ENTRYPOINT ["bash", "./migrate.sh"]

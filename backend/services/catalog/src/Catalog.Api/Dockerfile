# Catalog API image. Build context: the repo root (see /.dockerignore)
#   docker build -f backend/services/catalog/src/Catalog.Api/Dockerfile -t ecommerce-catalog .
# Runtime configuration (env vars): see docs/DEPLOYMENT.md

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

# Analyzer and code-style settings shared with local builds and CI (TreatWarningsAsErrors is on)
COPY .editorconfig ./
WORKDIR /src/backend

# Shared build settings, central package versions and the SDK pin
COPY backend/global.json backend/nuget.config backend/Directory.Build.props backend/Directory.Build.rsp backend/Directory.Packages.props ./
# Only the projects this service needs (no tests, no other services)
COPY backend/building-blocks/BuildingBlocks.Core/ building-blocks/BuildingBlocks.Core/
COPY backend/building-blocks/BuildingBlocks.Infrastructure/ building-blocks/BuildingBlocks.Infrastructure/
COPY backend/building-blocks/BuildingBlocks.Web/ building-blocks/BuildingBlocks.Web/
COPY backend/contracts/ contracts/
COPY backend/services/catalog/src/ services/catalog/src/

RUN dotnet restore services/catalog/src/Catalog.Api --locked-mode
RUN dotnet publish services/catalog/src/Catalog.Api -c Release --no-restore -o /app -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
# The base image listens on 8080 (ASPNETCORE_HTTP_PORTS) and provides the non-root 'app' user.
ENV ASPNETCORE_ENVIRONMENT=Production DOTNET_CLI_TELEMETRY_OPTOUT=1
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Catalog.Api.dll"]

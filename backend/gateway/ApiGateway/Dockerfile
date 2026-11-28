# API gateway (YARP) image. Build context: the repo root (see /.dockerignore)
#   docker build -f backend/gateway/ApiGateway/Dockerfile -t ecommerce-gateway .
# Runtime configuration (env vars): see docs/DEPLOYMENT.md

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

# Analyzer and code-style settings shared with local builds and CI (TreatWarningsAsErrors is on)
COPY .editorconfig ./
WORKDIR /src/backend

COPY backend/global.json backend/nuget.config backend/Directory.Build.props backend/Directory.Build.rsp backend/Directory.Packages.props ./
COPY backend/building-blocks/BuildingBlocks.Core/ building-blocks/BuildingBlocks.Core/
COPY backend/building-blocks/BuildingBlocks.Web/ building-blocks/BuildingBlocks.Web/
COPY backend/gateway/ApiGateway/ gateway/ApiGateway/

RUN dotnet restore gateway/ApiGateway --locked-mode
RUN dotnet publish gateway/ApiGateway -c Release --no-restore -o /app -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production DOTNET_CLI_TELEMETRY_OPTOUT=1
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "ApiGateway.dll"]

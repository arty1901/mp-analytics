# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /src
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1

COPY .editorconfig ./
COPY backend/Directory.Build.props backend/Directory.Packages.props ./backend/
COPY backend/src/MpAnalytics.Api/MpAnalytics.Api.csproj backend/src/MpAnalytics.Api/
COPY backend/src/MpAnalytics.Ai/MpAnalytics.Ai.csproj backend/src/MpAnalytics.Ai/
COPY backend/src/MpAnalytics.Contracts/MpAnalytics.Contracts.csproj backend/src/MpAnalytics.Contracts/
COPY backend/src/MpAnalytics.Core/MpAnalytics.Core.csproj backend/src/MpAnalytics.Core/
COPY backend/src/MpAnalytics.Infrastructure/MpAnalytics.Infrastructure.csproj backend/src/MpAnalytics.Infrastructure/
COPY backend/src/MpAnalytics.Jobs/MpAnalytics.Jobs.csproj backend/src/MpAnalytics.Jobs/
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet restore backend/src/MpAnalytics.Api/MpAnalytics.Api.csproj

COPY backend/src/ ./backend/src/
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet publish backend/src/MpAnalytics.Api/MpAnalytics.Api.csproj \
        -c Release \
        --no-restore \
        -o /app/publish \
        -p:UseAppHost=false \
        -p:DebugType=None \
        -p:DebugSymbols=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0-alpine AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_EnableDiagnostics=0
RUN apk add --no-cache tzdata icu-libs krb5-libs

COPY --from=build /app/publish ./
USER $APP_UID
EXPOSE 8080

ENTRYPOINT ["dotnet", "MpAnalytics.Api.dll"]

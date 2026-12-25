# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
WORKDIR /src

RUN apt-get update \
    && apt-get install -y --no-install-recommends clang zlib1g-dev \
    && rm -rf /var/lib/apt/lists/*

# Restore NuGet dependencies first for layer caching
COPY Directory.Build.props ./
COPY src/FourHillTyper/FourHillTyper.csproj src/FourHillTyper/
RUN dotnet restore src/FourHillTyper/FourHillTyper.csproj -r linux-x64

# Copy application source (including pre-built wwwroot/css/app.css & wwwroot/js/*)
COPY src/FourHillTyper/ src/FourHillTyper/

# Publish self-contained Native AOT binary
RUN dotnet publish src/FourHillTyper/FourHillTyper.csproj \
    -c Release \
    -r linux-x64 \
    --no-restore \
    -p:StripSymbols=true \
    -o /app/publish \
    && mkdir -p /app/data \
    && chown -R 1654:1654 /app/data /app/publish

# Ultra-small chiseled Ubuntu runtime-deps image (no .NET JIT/CLR needed for Native AOT)
FROM mcr.microsoft.com/dotnet/runtime-deps:10.0-noble-chiseled AS final
WORKDIR /app

LABEL org.opencontainers.image.source="https://github.com/wiechecdawid/FourHillTournamentTyper"

COPY --from=build --chown=1654:1654 /app/publish ./
COPY --from=build --chown=1654:1654 /app/data ./data

ENV ASPNETCORE_URLS=http://0.0.0.0:8080 \
    TYPER_DB_PATH=/app/data/typer.db

EXPOSE 8080
VOLUME ["/app/data"]

ENTRYPOINT ["/app/FourHillTyper"]

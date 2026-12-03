# Build context = repository root (see docker-compose.yml)

# ---------- build stage ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY backend/ ./backend/

RUN dotnet restore backend/src/Host/SwiftDrop.Host/SwiftDrop.Host.csproj

RUN dotnet publish backend/src/Host/SwiftDrop.Host/SwiftDrop.Host.csproj \
    -c Release -o /app/publish --no-restore /p:UseAppHost=false

# ---------- runtime stage ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

# Folders for uploaded delivery-proof images and SQLite databases (mounted as volumes)
RUN mkdir -p /app/uploads /app/data && chown -R app:app /app/uploads /app/data

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

USER app
ENTRYPOINT ["dotnet", "SwiftDrop.Host.dll"]
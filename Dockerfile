# ==============================================================================
# kiot-lite Production Dockerfile (.NET 8 LTS + Debian + PostgreSQL 16 Client)
# ==============================================================================

FROM mcr.microsoft.com/dotnet/sdk:8.0-bookworm AS build
WORKDIR /src

COPY global.json ./
COPY src/KiotLite.Web/KiotLite.Web.csproj src/KiotLite.Web/
RUN dotnet restore src/KiotLite.Web/KiotLite.Web.csproj

COPY src/KiotLite.Web/ src/KiotLite.Web/
RUN dotnet publish src/KiotLite.Web/KiotLite.Web.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0-bookworm-slim AS final

# Debian Bookworm: cai tzdata, DejaVu Sans (QuestPDF & ClosedXML) va postgresql-client-16 (pg_dump/pg_restore)
RUN apt-get update \
    && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
        ca-certificates \
        curl \
        gnupg \
        tzdata \
        fontconfig \
        fonts-dejavu-core \
    && install -d /usr/share/keyrings \
    && curl -fsSL https://www.postgresql.org/media/keys/ACCC4CF8.asc \
        | gpg --dearmor -o /usr/share/keyrings/postgresql-keyring.gpg \
    && echo "deb [signed-by=/usr/share/keyrings/postgresql-keyring.gpg] https://apt.postgresql.org/pub/repos/apt bookworm-pgdg main" \
        > /etc/apt/sources.list.d/pgdg.list \
    && apt-get update \
    && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends postgresql-client-16 \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
RUN mkdir -p /app/keys /app/backups \
    && chown -R $APP_UID:$APP_UID /app/keys /app/backups

COPY --from=build /app/publish .
COPY db/migrations ./db/migrations

ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    TZ=Asia/Ho_Chi_Minh

USER $APP_UID
EXPOSE 8080

HEALTHCHECK --interval=15s --timeout=5s --start-period=20s --retries=5 \
    CMD curl -fsS http://127.0.0.1:8080/health || exit 1

ENTRYPOINT ["dotnet", "KiotLite.Web.dll"]

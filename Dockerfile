# syntax=docker/dockerfile:1

# ---- 1. Build the Vue SPA ----
FROM node:24-alpine AS frontend
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

# ---- 2. Build & publish the ASP.NET Core backend ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
WORKDIR /src/backend
# Restore first (layer cache): central package versions + project files only.
COPY backend/Directory.Packages.props ./
COPY backend/src/TightLines.Core/TightLines.Core.csproj src/TightLines.Core/
COPY backend/src/TightLines.Web/TightLines.Web.csproj src/TightLines.Web/
RUN dotnet restore src/TightLines.Web/TightLines.Web.csproj
COPY backend/src/TightLines.Core/ src/TightLines.Core/
COPY backend/src/TightLines.Web/ src/TightLines.Web/
RUN --mount=type=secret,id=sixlabors,target=/src/backend/src/TightLines.Web/sixlabors.lic,required=true \
    dotnet publish src/TightLines.Web/TightLines.Web.csproj -c Release -o /app/publish --no-restore

# ---- 3. Runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=backend /app/publish ./
COPY --from=frontend /src/frontend/dist ./wwwroot/
# libgssapi-krb5-2: Npgsql probes for GSSAPI on connect and logs an error if it is missing.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /app/uploads \
    && chown -R app:app /app/uploads
USER app
ENV ASPNETCORE_URLS=http://+:8080 \
    Storage__UploadsPath=/app/uploads
EXPOSE 8080
ENTRYPOINT ["dotnet", "TightLines.Web.dll"]

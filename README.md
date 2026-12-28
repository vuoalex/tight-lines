# Tight Lines

Social fishing log for anglers. ASP.NET Core (.NET 10) Minimal API + EF Core/PostgreSQL backend,
Vue 3 + Vite frontend, shipped as one same-origin container.

## Prerequisites

- .NET 10 SDK
- Node.js 24
- Docker (Desktop) with Compose

## Local development

```bash
docker compose up -d                       # PostgreSQL 17 on :5432 (tightlines + tightlines_test)

cd backend
dotnet tool restore                        # dotnet-ef
dotnet ef database update --project src/TightLines.Web
cd src/TightLines.Web && dotnet watch      # API on http://localhost:5000

cd frontend
npm install
npm run dev                                # http://localhost:5173 (proxies /api to :5000)
```

## Tests & checks

```bash
cd backend && dotnet test TightLines.slnx  # unit + PostgreSQL integration tests (Postgres must be up)
cd frontend && npm run lint && npm run build
```

Integration tests use `ConnectionStrings__TestDb`, defaulting to the local `tightlines_test` database.
See `.env.example` for configuration keys.

## Production-like Docker run

> Building the production image requires a Six Labors licence for ImageSharp.
> Local development and Debug tests work without a key.

```bash
docker compose --profile prod up --build -d
# App + API: http://localhost:8080   Health: http://localhost:8080/api/health
```

Uploads are stored in the `uploads` volume at `/app/uploads`, never in `wwwroot`.

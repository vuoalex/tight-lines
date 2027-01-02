# Tight Lines — AGENTS.md

Fishing catch-log social app. Monorepo: ASP.NET Core Minimal API (.NET 10) + EF Core/PostgreSQL in `backend/`,
Vue 3 + Vite SPA in `frontend/`, served same-origin in production. Feature specs live in `docs/`.

## Commands

```bash
docker compose up -d                                   # Postgres 17 (dbs: tightlines + tightlines_test)
cd backend/src/TightLines.Web && dotnet watch          # API on http://localhost:5000
cd frontend && npm run dev                             # SPA on http://localhost:5173 (proxies /api -> :5000)

cd backend && dotnet test TightLines.slnx                          # all tests (needs Postgres up)
cd backend && dotnet test tests/TightLines.Core.Tests              # unit tests only (no DB)
cd backend && dotnet test tests/TightLines.Web.Tests               # PostgreSQL integration tests

cd backend && dotnet tool restore                                  # pinned dotnet-ef
cd backend && dotnet ef migrations add <Name> --project src/TightLines.Web --output-dir Data/Migrations
cd backend && dotnet ef database update --project src/TightLines.Web

cd frontend && npm run lint && npm run build           # build = vue-tsc type-check + vite build
docker compose --profile prod up --build -d            # prod image on http://localhost:8080
```

## Architecture guardrails

- `TightLines.Core` has **zero** NuGet packages and no EF Core, ASP.NET Core or HTTP dependencies.
  It holds enums and pure rules (visibility, moderation) only.
- Pragmatic Minimal API + EF Core directly in `TightLines.Web`. No MediatR, generic repositories,
  or extra service/repository layers "for later".
- Never store or serve user-uploaded images from `wwwroot`. Store them via `IImageStorageService`
  under `Storage:UploadsPath` and serve through visibility-checked endpoints.
- Same-origin SPA — do not break:
  - keep `UseDefaultFiles()` + `UseStaticFiles()` (not `MapStaticAssets()`);
  - keep `app.Map("/api/{**catchall}", ...)` 404 **before** `MapFallbackToFile("index.html")`;
  - keep Identity cookie `OnRedirectToLogin` → 401 and `OnRedirectToAccessDenied` → 403;
  - do **not** add `UseHttpsRedirection()` (TLS terminates at the hosting proxy; forwarded headers are on).

## Stack conventions

- Central Package Management: every NuGet version lives in `backend/Directory.Packages.props`.
  `<PackageReference>` in `.csproj` never has a `Version`.
- PostgreSQL + EF Core: `UseSnakeCaseNamingConvention()`; `int` keys (`IdentityUser<int>`, `IdentityRole<int>`).
  Migrations go in `TightLines.Web/Data/Migrations`.
- Frontend: Vue 3 `<script setup lang="ts">`, plain CSS (no Tailwind / UI kits), `lucide-vue-next` icons.
  All HTTP goes through `frontend/src/api/` using relative `/api/...` paths (`credentials: 'same-origin'`).

## Simplicity and MVP scope

- Prefer straightforward code that is easy to read and explain.
- Build for current requirements. If a rare edge case adds substantial complexity,
  explain the trade-off before implementing it.
- Preserve authorization, privacy and data integrity when simplifying.
- Prioritize tests that cover meaningful business rules and realistic user scenarios.

## Workflow & testing

- Check `docs/` for a feature spec before implementing anything non-trivial.
- Pure visibility and moderation rules in `Core`: TDD with xUnit + NSubstitute.
- Visibility queries and image access: PostgreSQL integration tests in `Web.Tests`
  (`WebApplicationFactory<Program>` against `tightlines_test`; override via `ConnectionStrings__TestDb`).
- Follow `FeedEndpointsTests.cs` for integration test style. Use descriptive variable names and explicit expected results.
  Group related tests with short section comments. Explain business rules, non-obvious setup and key state changes.
- Run `dotnet test` and `npm run lint && npm run build` before calling work done.

## Accessibility (WCAG 2.1 AA)

- Semantic HTML (landmarks, headings, real `<button>`/`<a>`), visible focus, full keyboard navigation.
- Form fields have explicit `<label>`s; mark required fields with the text "required", not color/asterisk alone.
- Icon-only controls get `aria-label`; decorative icons get `aria-hidden="true"`.
- Catch images always have meaningful `alt` text.

## Git

- Conventional Commits: `feat:`, `fix:`, `test:`, `docs:`, `refactor:`, `chore:` (scopes ok: `feat(auth): ...`).
- Always ask the user and get approval before `git commit`. Never `git push` unless explicitly asked.

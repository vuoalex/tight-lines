# Feature Spec: Authentication & Role Access

## 1. Scope

**In scope:**
* Member registration, login, logout, and session check (`GET /api/auth/me`) using ASP.NET Core Identity cookies.
* Seeded `Member` and `Admin` roles (new registrations always receive `Member`), plus a config-driven admin account seed.
* Vue 3 `authStore` (Pinia), typed auth API client, `LoginView.vue`, `RegisterView.vue`, `ForbiddenView.vue`, role-aware navbar, and Vue Router guards (`guestOnly`, `requiresAuth`, `requiresAdmin`).
* Built-in .NET 10 request validation (`AddValidation()`) returning `ProblemDetails` / `ValidationProblemDetails`.
* PostgreSQL integration tests for the auth endpoints in `TightLines.Web.Tests`.

**Out of scope (post-MVP):**
* Email confirmation, password reset emails, and 2FA.
* Role management UI. Admins are config-seeded (see §2); this is a backlog item in the project plan.
* User bans. These come in Sprint 3 (moderation), from the reported-posts queue.

**Deferred (post-MVP polish):**
* **Rate limiting** on `/login` and `/register` (`AddRateLimiter`, `429` responses). Until then, account lockout is the only brute-force protection.
* **Data Protection key persistence** (`PersistKeysToFileSystem` on a Docker volume). Until then, the cookie encryption keys live inside the container, so a container restart or redeploy logs everyone out.

**Deferred to Sprint 3 (moderation):**
* **Security-stamp revalidation** (`SecurityStampValidatorOptions.ValidationInterval` = 1 minute, plus `UpdateSecurityStampAsync` when a user is banned). It ships together with user bans so a banned user's session ends promptly. Until then, a cookie is only re-checked against the database every 30 minutes (Identity's default).

---

## 2. Backend: Identity, Roles & Cookie Rules

### User model (`Data/Entities/AppUser.cs`)
* Keep the existing `AppUser : IdentityUser<int>`.
* **Remove the `Handle` property** together with its unique index and config in `AppDbContext`. Identity's built-in `UserName` (unique through `NormalizedUserName`) is the only source of truth for the public handle.
  * New migration: `dotnet ef migrations add RemoveUserHandle --project src/TightLines.Web --output-dir Data/Migrations`.
* Keep `DisplayName` (non-unique, max 64). Registration sets it to the handle. Editing it belongs to a later profile feature.
* **Naming at the boundary:** the database and Identity use `UserName`. The API and frontend always call it `handle` (`RegisterRequest.Handle`, `AuthUserResponse.Handle`, Vue `CurrentUser.handle`).

### Identity options (`AddIdentity<AppUser, IdentityRole<int>>`)
* `User.RequireUniqueEmail = true` (already set).
* `User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_"`, which matches the handle regex. The rule then holds for every user created, including seeded ones, not only through the DTO.
* Handles are 3–20 characters (enforced by the DTO). Uniqueness is case-insensitive through `NormalizedUserName`, so `Alex` and `alex` collide.
* **Password policy:**
  * `RequiredLength = 8`
  * `RequireDigit = true`
  * `RequireLowercase = true`
  * `RequireUppercase = false`
  * `RequireNonAlphanumeric = false`
  * `RequiredUniqueChars = 1`
  * The helper text in `RegisterView.vue` must say exactly: *"At least 8 characters, including a number and a lowercase letter."*
* **Lockout:** `Lockout.AllowedForNewUsers = true`, `MaxFailedAccessAttempts = 5`, `DefaultLockoutTimeSpan = 5 minutes` (Identity defaults, set explicitly for clarity).

### Cookie settings (`ConfigureApplicationCookie`)
These are already in `Program.cs`; keep them unchanged:
* `HttpOnly = true`
* `SameSite = SameSiteMode.Lax`
* `SecurePolicy = CookieSecurePolicy.SameAsRequest`
* `OnRedirectToLogin` → `401`, `OnRedirectToAccessDenied` → `403`

**Add:**
* `ExpireTimeSpan = TimeSpan.FromDays(7)`
* `SlidingExpiration = true`

**CSRF:** `SameSite=Lax` together with JSON-only request bodies is the CSRF protection. A cross-site HTML form cannot send `application/json`, so Minimal API rejects it with `415`. **Rule:** a `GET` endpoint never changes state.

### Authorization policy
* `AddAuthorizationBuilder().AddPolicy("Admin", p => p.RequireRole("Admin"))`.

### Role & admin seeding (`Data/IdentitySeeder.cs`)
Runs at startup, after migrations, in **every** environment. It is idempotent:
1. Make sure the roles `"Member"` and `"Admin"` exist.
2. If **both** `Seed:AdminEmail` and `Seed:AdminPassword` are set:
   1. Look up the configured email. Leave any existing account unchanged, including its password and roles. Log a warning if it lacks the `Admin` role. A matching email alone does not establish account ownership.
   2. For a new account, use the handle from `Seed:AdminHandle`, or `admin` if that's unset, and set `DisplayName` to the handle.
   3. Create the account and assign both `Member` and `Admin` in one transaction. If Identity rejects either operation, log a warning and roll back the transaction.
3. If either value is missing, skip the admin step silently.
4. Never log the password.

Local dev uses `dotnet user-secrets`. Production uses environment variables (`Seed__AdminEmail`, `Seed__AdminPassword`).

### Request validation
* `builder.Services.AddValidation()`. DTO validation failures return `400` `ValidationProblemDetails` automatically.

---

## 3. API Contract

### Auth endpoints (`Endpoints/AuthEndpoints.cs`)

All routes live under `/api/auth`.

| Method | Path | Access | Success | Error responses |
|---|---|---|---|---|
| `POST` | `/api/auth/register` | Anonymous | `201 Created` (`Location: /api/auth/me`, `AuthUserResponse`) + sets persistent cookie | `400` validation / duplicate email or handle |
| `POST` | `/api/auth/login` | Anonymous | `200 OK` (`AuthUserResponse`) + sets cookie | `400` validation, `401` invalid credentials **or locked out** |
| `POST` | `/api/auth/logout` | Anonymous (idempotent) | `204 No Content` + clears cookie | — |
| `GET` | `/api/auth/me` | Authenticated | `200 OK` (`AuthUserResponse`) | `401` |

### Admin smoke endpoint (`Endpoints/AdminEndpoints.cs`)

| Method | Path | Access | Success | Error responses |
|---|---|---|---|---|
| `GET` | `/api/admin/ping` | `Admin` policy | `204 No Content` | `401` guest, `403` non-admin |

This endpoint gives the integration tests and `AdminModerationView.vue` a real server-side role check. The moderation feature replaces or extends it.

### DTOs (`Dtos/AuthDtos.cs`)

```csharp
public sealed record RegisterRequest(
    [Required, StringLength(20, MinimumLength = 3)]
    [RegularExpression(@"^[a-zA-Z0-9_-]+$", ErrorMessage = "Handle may only contain letters, numbers, hyphens, and underscores.")]
    string Handle,

    [Required, EmailAddress, StringLength(256)]
    string Email,

    [Required, StringLength(128, MinimumLength = 8)]
    string Password);

public sealed record LoginRequest(
    [Required, EmailAddress]
    string Email,

    [Required]
    string Password,

    bool RememberMe = false);

public sealed record AuthUserResponse(
    int Id,
    string Handle,
    string DisplayName,
    string Email,
    IReadOnlyList<string> Roles);
```

`AuthUserResponse` is built from `AppUser` with `Handle = user.UserName`.

### Error shape & field keys
* Every error body is `ProblemDetails` or `ValidationProblemDetails` (`application/problem+json`).
* Field keys in `errors` are **camelCase DTO property names**: `handle`, `email`, `password`. The server uses these keys when it maps Identity errors. The client also normalizes every key it receives (see §4), so the casing `AddValidation()` produces doesn't matter.
* **Identity error mapping** (register), by `IdentityError.Code`:

  | Code | Field key |
  |---|---|
  | `Password*` (e.g. `PasswordTooShort`, `PasswordRequiresDigit`) | `password` |
  | `*UserName` (`DuplicateUserName`, `InvalidUserName`) | `handle` |
  | `*Email` (`DuplicateEmail`, `InvalidEmail`) | `email` |
  | anything else | `""` (form-level; shown in the form's alert) |

  Return the result with `TypedResults.ValidationProblem(errors)`.

### Endpoint behavior rules
* **Register:**
  1. Create an `AppUser` with `UserName = Handle`, `Email`, and `DisplayName = Handle`.
  2. If creation fails, map the errors as described above and return `400`.
  3. Add the user to `"Member"`.
  4. `SignInManager.SignInAsync(user, isPersistent: true)`. The cookie is persistent for 7 days, sliding.
  5. Return `TypedResults.Created("/api/auth/me", response)`.
  * Note: a duplicate email or handle error reveals that the account exists. This is accepted for registration UX.
* **Login:**
  1. `FindByEmailAsync`, then `CheckPasswordSignInAsync(user, password, lockoutOnFailure: true)`.
  2. If the user is null, the password fails, `IsLockedOut` is true, or `IsNotAllowed` is true, return the **same** `401` `ProblemDetails` (`title: "Invalid email or password."`). There is no `423`, so lockout does not reveal which emails exist.
  3. On success, `SignInAsync(user, isPersistent: request.RememberMe)`.
  * Accepted MVP trade-off: an unknown email returns faster than a wrong password (no hash check), so response timing can reveal whether an email exists.
* **Logout:** Call `SignInManager.SignOutAsync()` and always return `204`, even with no cookie or an expired one.
* **Me:** `RequireAuthorization()`. Call `UserManager.GetUserAsync(principal)`.
  * If the user is null (the cookie references a deleted user), call `SignOutAsync()` and return `401`.
  * Otherwise read the roles with `GetRolesAsync(user)` and return `200`.

---

## 4. Frontend: Client, Store, Router & Views

### `src/api/client.ts` (extend the existing file)
* Extend `ApiError` with:

  ```ts
  class ApiError extends Error {
    status: number
    title: string
    detail?: string
    fieldErrors: Record<string, string[]>   // keys normalized
  }
  ```

* For a non-OK response whose content type contains `json`, parse the body as `ProblemDetails`. Otherwise fall back to a generic title.
* **Key normalization:** lower-case the first character of each `errors` key (`Handle` → `handle`, `Password` → `password`). Keep `""` as the form-level key.
* **Global session-expiry hook:** export `setUnauthorizedHandler(fn: () => void)`.
  * `apiFetch` calls the handler on any `401`, **except** responses from `/api/auth/me` and `/api/auth/login` (for those, `401` is the expected answer).
  * `apiFetch` still throws the `ApiError` afterwards.
  * The hook exists so `client.ts` doesn't need to import the store or the router (which would be a circular import).

### `src/api/auth.ts`
* Typed wrappers over `apiFetch`: `register`, `login`, `logout`, `getMe`. They use the `/api/auth/...` paths.
* Types:
  * `CurrentUser { id: number; handle: string; displayName: string; email: string; roles: string[] }`
  * `RegisterPayload { handle; email; password }`
  * `LoginPayload { email; password; rememberMe }`

### `src/stores/auth.ts` (extend the existing file)
* **State:** `user: CurrentUser | null`, `initialized: boolean`, `loading: boolean`.
* **Getters:** `isAuthenticated` (`user !== null`), `isAdmin` (`user?.roles.includes('Admin') ?? false`).
* **Actions:**
  * `init()`
    * Deduplicate concurrent calls with a stored in-flight promise.
    * Call `getMe()` inside `try/catch/finally`:
      * `200` → set `user`;
      * `401` → `user = null` (the expected result for guests);
      * any other error (`5xx`, network) → `user = null`, and log a warning.
    * In `finally`, set `initialized = true`. Route guards must never hang or throw because the API is down.
  * `register(payload)` / `login(payload)`: set `loading`, call the API, then set `user`. Rethrow `ApiError` so the view can show field errors.
  * `logout()`: call the API inside `try`, and in `finally` set `user = null`. A network failure still ends the local session.
  * `clearSession()`: set `user = null`. The 401 hook calls this.
* The existing `clear()` is renamed to `clearSession()`.

### `src/main.ts` (wiring)
Register `setUnauthorizedHandler` with this logic:
1. Call `auth.clearSession()`.
2. If `router.currentRoute.value.meta.requiresAuth` (or `requiresAdmin`), go to `router.replace({ name: 'login', query: { redirect: currentRoute.fullPath } })`.

### `src/router/index.ts` (guards, meta & title)
* **Typed meta**, at the top of `src/router/index.ts`:

  ```ts
  declare module 'vue-router' {
    interface RouteMeta {
      title: string
      guestOnly?: boolean
      requiresAuth?: boolean
      requiresAdmin?: boolean   // implies requiresAuth
    }
  }
  ```

* **Routes:**

  | Path | Name | View | Meta |
  |---|---|---|---|
  | `/` | `gallery` | `GalleryView` ([06-feeds](06-feeds.md)) | |
  | `/feed` | `feed` | `FeedView` ([06-feeds](06-feeds.md)) | `requiresAuth` |
  | `/login` | `login` | `LoginView` | `guestOnly` |
  | `/register` | `register` | `RegisterView` | `guestOnly` |
  | `/admin` | `admin` | `AdminModerationView` (placeholder) | `requiresAdmin` |
  | `/forbidden` | `forbidden` | `ForbiddenView` | |

* **`router.beforeEach`:**
  1. If `!auth.initialized`, `await auth.init()`.
  2. If `(requiresAuth || requiresAdmin) && !isAuthenticated`, go to `{ name: 'login', query: { redirect: to.fullPath } }`.
  3. If `requiresAdmin && !isAdmin`, go to `{ name: 'forbidden' }`.
  4. If `guestOnly && isAuthenticated`, go to `/feed`.
* **`router.afterEach`:** `document.title = \`${to.meta.title} – Tight Lines\``.
* **Safe redirect helper** (`src/router/safeRedirect.ts`):

  ```ts
  export function safeRedirect(raw: unknown, fallback = '/feed'): string {
    if (typeof raw !== 'string' || raw === '') return fallback
    try {
      const url = new URL(raw, window.location.origin)
      if (url.origin !== window.location.origin) return fallback
      return url.pathname + url.search + url.hash
    } catch {
      return fallback
    }
  }
  ```

  This rejects `//evil.com`, `/\evil.com`, `https://evil.com`, and `javascript:`. Login and register both use it after success.

### Views & components
* **Shared helpers:** `components/FormField.vue` (label, "(required)", hint, error and ARIA wiring), `composables/useFormErrors.ts` (field/form errors and focus-on-error), `assets/base.css` (focus styles, form layout), and `api/admin.ts` (`pingAdmin`).
* **`App.vue`** owns the "Skip to content" link, `<AppNavbar />`, and `<main id="main">`. Views render inside `<main>` and don't add their own.
* **Shared form rules (both auth views):**
  * `<form novalidate>`, so errors are shown in our own accessible markup rather than browser bubbles.
  * Each required field's label contains the visible text "(required)" (e.g. `Email <span class="req">(required)</span>`), and the input has `required` / `aria-required="true"`.
  * Field errors come from `ApiError.fieldErrors[key]` and client-side checks. Each one is rendered in an element with an id, linked through `aria-describedby`, with `aria-invalid="true"` on the input.
  * Form-level errors (`title`, `fieldErrors['']`, network) appear in a `<div role="alert" tabindex="-1">`.
  * **Focus on error:** after a failed submit, focus the alert if it is shown; otherwise focus the first invalid field.
  * The submit button shows a loading state and is `disabled` while the request is running.
* **`LoginView.vue` (`/login`):**
  * `<h1>Log in</h1>`
  * Email (`autocomplete="email"`), password (`autocomplete="current-password"`), "Remember me" checkbox, link to `/register`.
  * On success: `router.replace(safeRedirect(route.query.redirect))`.
* **`RegisterView.vue` (`/register`):**
  * `<h1>Create account</h1>`
  * Handle (`autocomplete="username"`, hint: "3–20 characters: letters, numbers, - and _"), email (`autocomplete="email"`), password and confirm password (`autocomplete="new-password"`).
  * A client-side check that the two passwords match. The confirm password is never sent to the server.
  * The password hint text from §2, linked through `aria-describedby` (alongside any error id).
  * Link to `/login`.
  * On success: `router.replace(safeRedirect(route.query.redirect))`.
* **`ForbiddenView.vue` (`/forbidden`):** `<h1>Access denied</h1>`, a short explanation, and a link to the gallery.
* **`AdminModerationView.vue` (`/admin`):** placeholder `<h1>Moderation</h1>`. On mount it calls `GET /api/admin/ping` and shows "Admin access confirmed" so the server-side role check is visible.
* **`AppNavbar.vue`** (two-word name required by the `vue/multi-word-component-names` lint rule):
  * Guests see Gallery, Log in and Sign up. The logo opens the gallery.
  * Members see Gallery, Feed and New post, with these actions in a bottom bar on mobile. The logo opens the feed.
  * The avatar opens My profile, Settings and Log out. Admins also see Moderation. See [navigation](design-system.md#navigation) for hover, touch and keyboard behavior.
  * **Logout:** `<button type="button">`. Its handler awaits `auth.logout()`. Then, if the current route has `requiresAuth` or `requiresAdmin`, it calls `router.replace('/')`.

### WCAG 2.1 AA checklist
* An explicit `<label :for="...">` on every input; no labels that are only placeholders. Required fields say "required" in text.
* Correct `autocomplete` attributes (`username`, `email`, `current-password`, `new-password`).
* Inline field errors linked through `aria-describedby`, with `aria-invalid="true"`.
* The form-level error is in `role="alert"`, and focus moves to the alert or the first invalid field after a failed submit.
* The logout control is a real `<button type="button">`, reachable and usable with the keyboard, with a visible focus style.
* The page title updates on every navigation (`router.afterEach`).

---

## 5. Done Criteria & Verification Cases

### Manual / end-to-end
1. A guest visits `/` and refreshes. The guest nav is shown; `GET /api/auth/me` returns `401` and nothing breaks.
2. Registering creates the user in PostgreSQL with the `Member` role and `display_name = user_name`. It sets an `HttpOnly`, `SameSite=Lax` cookie, updates `authStore`, and redirects away from `/register`.
3. Refreshing the browser keeps the user logged in. `GET /api/auth/me` returns `200` with `handle`, `displayName`, `roles: ["Member"]`.
4. Visiting `/login` or `/register` while logged in redirects away. Visiting `/admin` as a `Member` shows `/forbidden`. Visiting `/admin` as the seeded `Admin` succeeds, and `/api/admin/ping` returns `204`.
5. Logging out clears the cookie and resets the UI to the guest state. Logging out while on `/admin` redirects to `/`.
6. Invalid inputs show `400` field errors under the matching fields, and focus moves to the error. A wrong password and a locked-out account both show the generic `"Invalid email or password."`.
7. `/login?redirect=//evil.com` and `/login?redirect=/\evil.com` land on `/feed` after login.
8. Stopping the API and loading the SPA shows the guest UI. Navigation still works (the `init()` `finally` path).

### Automated: `TightLines.Web.Tests` auth integration tests (`AuthEndpointsTests.cs`)
Use unique handles and emails per test (e.g. a GUID suffix), because the test database is shared.
1. **Register → me:** `POST /register` returns `201` with `Location: /api/auth/me`. `Set-Cookie` contains `httponly` and `samesite=lax`. A following `GET /me` with the same client returns `200`, `roles == ["Member"]`, and `displayName == handle`.
2. **Duplicate & invalid register:**
   * a duplicate handle returns `400` with an `errors.handle` key;
   * a duplicate email returns `400` with an `errors.email` key;
   * a weak password returns `400` with an `errors.password` key;
   * a malformed DTO (e.g. a handle with `@`) returns `400` with `ValidationProblemDetails`.
3. **Generic login failure:** a wrong password and an unknown email both return `401` with identical `title` values.
4. **Lockout stays generic:** after 5 wrong passwords, the correct password still returns `401` (not `423`, not `200`).
5. **Role guard:** `GET /api/admin/ping` returns `401` for a guest, `403` for a Member, and `204` for an admin. Seed the admin through config in the factory, or add the role to a test user with `UserManager`.
6. **Logout:** `POST /logout` returns `204`, and a following `GET /me` returns `401`. `POST /logout` with no cookie also returns `204`.

Startup seeding integration tests (`IdentitySeederTests.cs`) verify that a new admin receives both roles, repeated startup preserves credentials, and a matching email never promotes a member. Missing or invalid credentials, a taken handle, and failed role assignment must leave no new account behind.

### Build gates
* `dotnet build` and `dotnet test TightLines.slnx` pass (Postgres up).
* `npm run lint` and `npm run build` pass cleanly.

---

## 6. Implementation Split (2 commits)

Each commit must leave the build green on its own. Ask for approval before each `git commit`.

### Commit 1: Backend (`feat(auth): add identity endpoints, roles and admin seed`)
* `AppUser`: remove `Handle` (and its config/index in `AppDbContext`), plus the `RemoveUserHandle` migration.
* `Program.cs`:
  * Identity options (handle characters, password policy, lockout);
  * cookie expiry and sliding expiration;
  * `"Admin"` authorization policy;
  * `AddValidation()`;
  * running `IdentitySeeder` at startup;
  * mapping the auth and admin endpoints (before the `/api/{**catchall}` 404).
* `Data/IdentitySeeder.cs` and `Data/AppRoles.cs` (role and policy name constants).
* `Dtos/AuthDtos.cs`.
* `Endpoints/AuthEndpoints.cs` (including the Identity error → field key mapping).
* `Endpoints/AdminEndpoints.cs` (`GET /api/admin/ping`).
* `tests/TightLines.Web.Tests/AuthEndpointsTests.cs` (the 6 cases in §5), plus `WebCollection.cs`: all web tests share one factory, so startup seeders don't race on a fresh database. The factory migrates before the host starts.
* **Gate:** `dotnet build` and `dotnet test TightLines.slnx` pass.

### Commit 2: Frontend (`feat(auth): add login, register and role-aware routing`)
* `src/api/client.ts` (`ApiError` with `fieldErrors`, key normalization, `setUnauthorizedHandler`).
* `src/api/auth.ts`.
* `src/stores/auth.ts`.
* `src/main.ts` (401 handler wiring).
* `src/router/index.ts` (routes, typed `RouteMeta`, guards, title).
* `src/router/safeRedirect.ts`.
* Views: `LoginView.vue`, `RegisterView.vue`, `ForbiddenView.vue`, `AdminModerationView.vue`.
* `src/components/AppNavbar.vue` (mounted in `App.vue`), plus the shared helpers listed in §4.
* **Gate:** `npm run lint` and `npm run build` pass. Then walk through manual checks 1–8 in §5 with both apps running.

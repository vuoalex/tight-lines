# Feature Spec: Visibility Rules & User Profiles

## 1. Scope

**In scope (Sprint 1):**
* `TightLines.Core` visibility rule (`VisibilityRules.CanView`), built with TDD. One rule serves both profiles and posts.
* `GET /api/profiles/{handle}` and `PUT /api/profiles/me`, with PostgreSQL integration tests.
* Vue `ProfileView` (`/u/:handle`) and `SettingsView` (`/settings`, profile section only), navbar links, and a default SVG avatar placeholder.
* Route-change focus management in `router.afterEach` (project plan §7).

**Out of scope (later sprints):**
* Avatar upload and serving. These come **early in Sprint 2**, sharing the image validation helper with post photo uploads. Avatars do **not** go through the moderation queue.
* Follows, friendships and blocks (tables, endpoints, buttons). These come in Sprint 2. Until then the only relationship the API can detect is "viewer is the owner" (see §3).
* The profile's list of posts (Sprint 2, together with posts).
* The `/settings` sections for pending friend requests and blocked users (Sprint 2).

---

## 2. Core: Visibility Rules (`TightLines.Core/Visibility/`)

### Types

```csharp
namespace TightLines.Core.Visibility;

/// How the viewer relates to the owner of the content. A guest is `default`.
public readonly record struct ViewerRelation(bool IsOwner, bool IsFriend, bool IsFollower, bool IsBlocked)
{
    public static ViewerRelation Guest => default;
    public static ViewerRelation Owner => new(IsOwner: true, IsFriend: false, IsFollower: false, IsBlocked: false);
}

public static class VisibilityRules
{
    public static bool CanView(VisibilityLevel level, ViewerRelation viewer);
}
```

* `IsBlocked` means a block exists **in either direction** between viewer and owner. The caller works this out; the rule doesn't care who blocked whom.
* `IsFriend` means an **accepted** friendship. A pending request doesn't count.

### Rules (in order of precedence)

1. **Owner** always sees their own content, at every level.
2. **Block** (either direction) hides content at every level, `Public` included.
3. **Level hierarchy** `Private < Friends < Followers < Public`; each level widens the audience:

| Level | Who can view (besides the owner) |
|---|---|
| `Public` | Everyone, including guests |
| `Followers` | Followers **and** friends |
| `Friends` | Friends only |
| `Private` | Nobody |

4. An undefined enum value is denied (fail closed).

**Consequence (tested):** the rule is monotonic. If a viewer can see content at some level, they can also see it at every wider level.

### Independent visibility settings
`AppUser.ProfileVisibility` and `Post.Visibility` use the same `VisibilityLevel` enum but are **independent**:
* profile visibility controls the profile page (bio, and in Sprint 2 the profile's post list);
* each post's own visibility controls that post, so an approved `Public` photo by a user with a private profile still appears in the public gallery.

### Tests (`tests/TightLines.Core.Tests/Visibility/VisibilityRulesTests.cs`)
Written first (TDD), with xUnit theories and no database or mocks:
* The full matrix: every level × named viewers (guest, follower, friend, follower and friend, owner, blocked follower-and-friend).
* The owner can view every level.
* A block hides every level, even for someone who is also a friend and a follower.
* An undefined level is denied.
* Monotonicity across every level and viewer.

---

## 3. Backend: Profile Endpoints (`Endpoints/ProfileEndpoints.cs`)

| Method | Path | Access | Success | Error responses |
|---|---|---|---|---|
| `GET` | `/api/profiles/{handle}` | Anonymous | `200 OK` (`ProfileResponse`, full or restricted) | `404` unknown handle (from Sprint 2: also when a block exists either way) |
| `PUT` | `/api/profiles/me` | Authenticated | `200 OK` (`ProfileResponse`, owner view) | `400` validation, `401` |

### DTOs (`Dtos/ProfileDtos.cs`)

```csharp
public sealed record ProfileResponse(
    int Id,
    string Handle,
    string DisplayName,
    bool IsOwner,
    bool IsRestricted,               // true → the fields below are null
    string? Bio,
    DateTimeOffset? CreatedAt,
    VisibilityLevel? ProfileVisibility);   // owner only

public sealed record UpdateProfileRequest(
    [Required, StringLength(32, MinimumLength = 1)]
    string DisplayName,

    [StringLength(500)]
    string? Bio,

    [Required]
    VisibilityLevel? ProfileVisibility);   // nullable so a missing value is a 400, not a silent "Private"
```

* The `display_name` column stays `varchar(64)`; the 32-character limit is enforced by the DTO only.
* **Enums as strings:** `ConfigureHttpJsonOptions` adds `JsonStringEnumConverter(allowIntegerValues: false)`, so the API sends and accepts `"Followers"`, not `2`.

### Behavior
* **`GET /api/profiles/{handle}`:**
  1. Look the user up with `UserManager.FindByNameAsync(handle)`, which is case-insensitive through `NormalizedUserName`. If there's no match, return `404` `ProblemDetails`.
  2. Build the `ViewerRelation` with a small helper, `ResolveViewerAsync(viewerId, ownerId)`.
     * In Sprint 1 it only detects `IsOwner`.
     * Sprint 2 extends it with follows, friendships and blocks. If `IsBlocked`, the endpoint returns `404`, hiding that the profile exists.
  3. If `VisibilityRules.CanView(user.ProfileVisibility, viewer)` is true, return the **full** response: `bio`, `createdAt`, plus `profileVisibility` for the owner.
  4. Otherwise return the **restricted** response: `id`, `handle`, `displayName`, `isRestricted: true`, with the other fields null. In [Sprint 2](03-social.md), Private profiles keep existing followers and allow friend requests, but prevent new follows.
  * In Sprint 1, `Friends` and `Followers` profiles therefore look restricted to everyone except the owner. This is expected.
* **`PUT /api/profiles/me`:**
  1. `RequireAuthorization()`. Load the current user with `GetUserAsync(principal)`. If the user no longer exists, return `401`.
  2. Trim `DisplayName`. If it's empty after trimming, return `400` with an error under `displayName`. Trim `Bio`, and store an empty bio as `null`.
  3. Save with `UserManager.UpdateAsync`, then return the owner view.
  * `GET /api/auth/me` returns the new `displayName` straight away, because it reads from the database.

### Integration tests (`tests/TightLines.Web.Tests/ProfileEndpointsTests.cs`)
These test our own decisions and code, not behavior ASP.NET Core already guarantees (e.g. that `[StringLength]` works).
1. **Own profile:** the owner gets the full response with `isOwner: true` and `profileVisibility`.
2. **Public profile, other viewer:** a guest gets the full response without `profileVisibility`. Lookup is case-insensitive (`ALICE` finds `alice`).
3. **Non-public profile, other viewer:** a `Private` / `Friends` / `Followers` profile gives a guest and a logged-in stranger `isRestricted: true` with `bio == null`.
4. **Unknown handle** returns `404`.
5. **`PUT` without login** returns `401`.
6. **`PUT` validation:**
   * a 33-character display name → `400` under `displayName` (the 32-character cap is our decision);
   * a missing `profileVisibility` → `400` under `profileVisibility` (guards the nullable-enum choice);
   * `"profileVisibility": 2` (a number) → `400` (guards the string-only enum converter).
7. **`PUT` trimming:** after saving `"  Trout Whisperer  "` with a bio of only spaces, a following `GET` shows the trimmed display name and `bio == null`.

---

## 4. Frontend

### `src/api/profiles.ts`
* Types:
  * `VisibilityLevel = 'Private' | 'Friends' | 'Followers' | 'Public'`
  * `Profile` (mirrors `ProfileResponse`)
  * `UpdateProfilePayload`
* Functions: `getProfile(handle)` (path segment URL-encoded) and `updateMyProfile(payload)`.

### Auth store
* Add `setDisplayName(name)` (or a general `patchUser`), so the navbar updates after saving settings without another `/me` call.

### Router
| Path | Name | View | Meta |
|---|---|---|---|
| `/u/:handle` | `profile` | `ProfileView` | `title: 'Profile'` |
| `/settings` | `settings` | `SettingsView` | `title: 'Settings'`, `requiresAuth` |

* `ProfileView` sets `document.title` to `@handle – Tight Lines` once the profile loads.
* **Focus on route change (`router.afterEach`):**
  * Skip the initial page load, so focus stays where the browser put it.
  * Otherwise, after `nextTick`, focus the new view's `<h1>` (given `tabindex="-1"`), falling back to `<main>`.
  * Rule: every view renders its `<h1>` straight away, never only after data has loaded, so focus has a target.

### Components & views
* **`UserAvatar.vue`:** default SVG avatar placeholder (e.g. lucide `CircleUserRound`), with a `size` prop. It's decorative (`aria-hidden="true"`), because the handle or display name is always shown next to it. In Sprint 2 it gets an optional image URL.
* **`FormField.vue`:** add a `multiline` prop that renders a `<textarea>`, and an optional `maxlength` that shows a live "n / 500" counter. The counter is linked through `aria-describedby` and not announced on every keystroke.
* **`ProfileView.vue` (`/u/:handle`):**
  * `<h1>` with the display name (until it loads, the handle from the route), then `@handle` and the avatar.
  * **Full profile:** show the bio only when it contains text. Keep the "Member since" date visible with or without a bio.
  * **Restricted:** "This profile is private." (Sprint 2 adds the follow and friend buttons here.)
  * **Owner:** an "Edit profile" link to `/settings`.
  * **404:** "No angler with this handle." with a link to the gallery. Other errors show the `role="alert"` pattern.
* **`SettingsView.vue` (`/settings`):** `<h1>Settings</h1>`, with a "Profile" section:
  * Display name (`required`, hint "Up to 32 characters").
  * Bio (`multiline`, `maxlength` 500, optional).
  * **Profile visibility:** a radio group inside a `<fieldset>` with `<legend>Who can see your profile?</legend>`. Each option has a short description:
    * Public: anyone, including visitors without an account;
    * Followers: your followers and friends;
    * Friends: only your friends;
    * Private: only you.
  * The form loads with `getProfile(auth.user.handle)`. It saves with `updateMyProfile`, then calls `auth.setDisplayName`, and shows "Profile saved." in a `role="status"` region.
  * Validation reuses `useFormErrors` (field errors and focus on the first error).
* **`AppNavbar.vue` and `AccountMenu.vue`** show the member's avatar, with My profile and Settings in the dropdown. The account button is named for the member's handle. Refresh the photo after a successful change and clear it on logout.

### WCAG 2.1 AA
* The radio group uses `<fieldset>`/`<legend>`, and each option's description is linked through `aria-describedby`.
* Save success is announced through `role="status"`; errors follow the existing alert and focus pattern.
* Focus moves to the `<h1>` on every client-side navigation (see Router).
* The avatar is decorative; the handle text carries the meaning.

---

## 5. Done Criteria & Verification

### Manual
1. `/u/<own handle>` shows the full profile with "Edit profile". The page title is `@handle – Tight Lines`.
2. Changing the display name, bio and visibility in `/settings` shows "Profile saved." The profile page reflects the change after a reload.
3. Setting the profile to `Private` and opening it as a guest (or another member) shows "This profile is private." and no bio.
4. `/u/does-not-exist` shows the not-found message. `/settings` as a guest goes to `/login?redirect=/settings`.
5. On every client-side navigation, focus lands on the new page's `<h1>` (checked with the keyboard and a screen reader or DevTools).
6. Server validation errors (e.g. a 33-character name sent past the client) appear under the matching field.

### Automated
* `TightLines.Core.Tests`: the visibility rule tests in §2.
* `TightLines.Web.Tests`: the profile endpoint tests in §3.

### Build gates
* `dotnet build`, `dotnet test TightLines.slnx`, `npm run lint`, `npm run build` all pass.

---

## 6. Implementation Split (3 commits)

Each commit must leave the build green on its own. Ask for approval before each `git commit`.

### Commit A: `feat(core): add visibility rules`
* `TightLines.Core/Visibility/ViewerRelation.cs`, `TightLines.Core/Visibility/VisibilityRules.cs`.
* `tests/TightLines.Core.Tests/Visibility/VisibilityRulesTests.cs`, written first (red → green).
* **Gate:** `dotnet test TightLines.slnx` passes.

### Commit B: `feat(profiles): add profile endpoints`
* `Dtos/ProfileDtos.cs`, `Endpoints/ProfileEndpoints.cs` (including `ResolveViewerAsync`).
* `Program.cs`: map the profile endpoints (before the `/api` catch-all), and add `JsonStringEnumConverter`.
* `tests/TightLines.Web.Tests/ProfileEndpointsTests.cs`.
* **Gate:** `dotnet build` and `dotnet test TightLines.slnx` pass.

### Commit C: `feat(profiles): add profile and settings views`
* `api/profiles.ts`, `stores/auth.ts` (`setDisplayName`), router routes and focus handling.
* `UserAvatar.vue`, `FormField.vue` (`multiline`, `maxlength`), `ProfileView.vue`, `SettingsView.vue`, `AppNavbar.vue`.
* **Gate:** `npm run lint` and `npm run build` pass, then manual checks 1–6.

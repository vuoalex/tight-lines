# Tight Lines — Project Plan & Architecture Overview

See the [design system](design-system.md) for the planned visual style, responsive navigation and page layouts.

## 1. Overview & Goal
Tight Lines is a six-week MVP social platform for anglers built on .NET 10 (ASP.NET Core Minimal API) and Vue 3.

* **Core value:** Anglers can keep a personal fishing log or share moments from a fishing trip (text, one photo or both, with optional date, location and catch details) with a chosen audience (`Private`, `Friends`, `Followers`, or `Public`).
* **Discovery & moderation** — Guests and members can browse approved Public photos in the gallery. Members also get a chronological feed from friends and people they follow. Public photos require approval. Members can report visible posts and comments by other people.
* **Target audience:** Fishing enthusiasts who want a dedicated log and community without unrelated social media noise.

### User Roles & Personas
* **Guest visitor:** Browses public gallery, public posts, and public profiles without an account; signs up/logs in to interact.
* **Member (Private fisherman / Social angler)** — Creates and edits posts, chooses an audience, follows anglers and manages friendships and blocks. Members can also like posts, leave comments and report content.
* **Admin (Moderator)** — Reviews Public photos, handles reports on posts and comments, and manages bans and reversals. The MVP seeds admin accounts from configuration.

---

## 2. Application Flow
1. **Guest:** Lands on Public Gallery (`/`) → views public posts and profiles → signs up or logs in when ready to interact.
2. **Member:** Lands on Personal Feed (`/feed`) → can browse Public Gallery, visit profiles (follow, friend request, block), view posts (like, comment, report), or create/edit posts.
3. **Publishing a post:**
   * New posts default to the author's profile visibility. The author can choose a different audience.
   * No image, or image on a non-public post (`Private`, `Friends`, `Followers`) → published immediately according to visibility level.
   * A photo on a `Public` post requires approval. Pending and rejected posts use the author's current profile audience, capped at Followers (including accepted friends). Approval releases the post publicly. See [04-posts §2](04-posts.md).
4. **Reporting** — Members can report someone else's visible post or comment once. At 10 distinct open reports, the app hides that item pending review. Hiding a comment leaves the parent post visible.
5. **Moderation** — Admins review photos and reports in `/admin`. Rejection keeps the post with its temporary audience and shares feedback only with the author. Removal hides the item from everyone on ordinary routes. Dismissal lifts an automatic hold and permanently closes the reports. Banning an author leaves reports open for a separate decision. See [07-moderation](07-moderation.md).

---

## 3. Architecture & Tech Stack

| Layer | Technology | Responsibility |
|---|---|---|
| **Frontend** | Vue 3, Vite, TypeScript, Vue Router, Pinia, plain CSS, Lucide icons | Client-side routing, views, form validation, global auth state (`authStore`), route guards (`guestOnly`, `requiresAuth`, `requiresAdmin`). |
| **Backend** | .NET 10, ASP.NET Core Minimal API, ASP.NET Core Identity | JSON and multipart endpoints, cookie-based auth, `Member` and `Admin` roles, request validation, protected image streaming. |
| **Domain Logic** | `TightLines.Core` (no external dependencies) | Pure business rules built with TDD: post/profile visibility, block precedence, image review transitions, reporting & auto-hide limits. |
| **Data & Storage** | EF Core (Code-First), PostgreSQL, local disk (Docker volume) | Relational persistence via `AppDbContext`. Uploaded images stored outside `wwwroot` and served only through visibility-checked endpoints. |
| **Testing & CI** | xUnit, NSubstitute, PostgreSQL test DB in Docker, GitHub Actions | Unit tests for `Core`, PostgreSQL integration tests for `Web`, CI build + test on every push. |
| **Deployment** | Docker Compose (local), single multi-stage Dockerfile (prod) | Same-origin SPA + API hosting on a container host (e.g. Render/Railway) with managed PostgreSQL and persistent disk storage for uploads. |

---

## 4. Site Map (Vue Client-Side Routes)

| Route | View | Access | Features |
|---|---|---|---|
| `/` | Public Gallery | Public | Browse approved Public photos; click through to public profiles and post details. |
| `/login`, `/register` | Auth | Guest only | Sign up and log in; redirect authenticated users to `/feed`. |
| `/feed` | Personal Feed | Member | Chronological feed of visible posts from followed anglers and friends. |
| `/posts/new`, `/posts/:id/edit` | Post Editor | Member (owner) | Share text, one photo or both. Choose visibility and optionally add date, location and catch details (species and weight). |
| `/posts/:id` | Post Details | Visibility-checked | View the post and photo, like, comment and report posts or comments. Authors can see photo rejection feedback. |
| `/u/:handle` | User Profile | Visibility-checked | View bio and accessible posts; follow, send/accept friend request, or block. |
| `/settings` | Account & Social | Member | Update display name, bio, profile visibility; manage pending friend requests and blocked users. |
| `/admin` | Admin Panel | Admin role | Photo review, Reports and History. Review pending photos, handle grouped reports, ban authors and reverse eligible decisions. |

---

## 5. API Endpoints Overview

| Group | Endpoints | Responsibility |
|---|---|---|
| **Auth** | `POST /api/auth/register\|login\|logout`, `GET /api/auth/me\|antiforgery` | Identity cookie auth, session handling, roles, current user summary and antiforgery tokens for uploads. |
| **Profiles & Social** | `GET /api/profiles/{handle}` (response includes `id`), `PUT /api/profiles/me`, `POST, DELETE /api/follows\|blocks/{userId}`, `POST, PUT, DELETE /api/friends/{userId}` | Profile visibility checks, editing your own profile, follow/unfollow, friend requests (a request to someone who already has a pending request to you auto-accepts it), and blocking (removing existing follows/friendships). |
| **Posts & Feeds** | `GET /api/gallery`, `GET /api/feed`, `GET /api/profiles/{handle}/posts`, `POST /api/posts`, `GET, PUT, DELETE /api/posts/{id}` | Create or edit a post containing text, one photo or both in one multipart form. Visibility queries match Core rules and exclude `AutoHidden` and `Removed` posts. |
| **Interactions** | `POST, DELETE /api/posts/{id}/like`, `GET /api/posts/{id}/likes`, `GET, POST /api/posts/{id}/comments`, `DELETE /api/posts/{id}/comments/{commentId}` | Likes with visible liker names and comments. See [05-interactions](05-interactions.md). |
| **Member Reports** | `POST /api/posts/{postId}/reports`, `POST /api/posts/{postId}/comments/{commentId}/reports` | Report a visible post or comment. Duplicate submissions leave the original report unchanged. |
| **Protected Images** | `GET /api/posts/{id}/image`, `PUT, DELETE /api/profiles/me/avatar`, `GET /api/profiles/{handle}/avatar` | Store uploads outside `wwwroot`. Apply post access rules to post photos. Avatars are public at all profile levels. Both image routes honor blocks. |
| **Admin Photo Review** | `GET /api/admin/images/pending`, `GET /api/admin/images/{postId}?version=…`, `POST /api/admin/images/{postId}/approve\|reject\|remove` | Review the current photo, approve or reject it, or remove the whole post. |
| **Admin Reports** | `GET /api/admin/reports`, `GET /api/admin/reports/{kind}/{id}`, `POST /api/admin/reports/{kind}/{id}/dismiss\|remove\|ban` | Group open reports by target. Use `posts` or `comments` for `{kind}`. Dismiss reports, remove the item or ban its author. |
| **Admin History** | `GET /api/admin/history`, `POST /api/admin/history/{actionId}/return-to-review\|restore\|unban` | Return a photo to review, restore removed content or unban a user. Dismissals are final. |

Admin decisions on posts use the reviewed version. History requires a version only when returning a photo to review. See [07-moderation §5](07-moderation.md#5-http-contract) for request bodies and responses.

---

## 6. Database Structure (PostgreSQL / EF Core)

> **Note on `Users`:** Backed by ASP.NET Core Identity (`AppUser : IdentityUser<int>`). Identity's built-in `UserName` (unique via `NormalizedUserName`) is the single database source of truth for the public `handle`, mapped to `handle` at the API/frontend boundary.

### Entities
* **`Users` (`AppUser`):** `Id` (PK), `UserName` (UK, exposed as `handle`), `DisplayName` (non-unique), `Bio`, `AvatarKey`, `ProfileVisibility` (enum), `IsBanned`, `CreatedAt`.
* **`Follows`:** `FollowerId` (PK, FK), `FolloweeId` (PK, FK), `CreatedAt`.
* **`Friendships`:** `RequesterId` (PK, FK), `AddresseeId` (PK, FK), `Status` (enum), `CreatedAt`, `RespondedAt`. At most one row per pair: if `B` sends a request to `A` while `A → B` is pending, the existing row is accepted instead of a reverse row being created.
* **`Blocks`:** `BlockerId` (PK, FK), `BlockedId` (PK, FK), `CreatedAt`.
* **`Posts`:** `Id` (PK), `AuthorId` (FK), `Text`, `Visibility` (enum), `Species`, `Weight`, `Location`, `EventDate`, `ImageKey`, `ImageAltText`, `ImageReviewStatus` (enum), `ImageRejectionId` (nullable FK to the current rejection action), `ModerationStatus` (enum), `CreatedAt`, `UpdatedAt`, `Version` (concurrency token).
* **`Comments`:** `Id` (PK), `PostId` (FK), `AuthorId` (FK), `Body`, `ModerationStatus` (enum), `CreatedAt`.
* **`Likes`:** `PostId` (PK, FK), `UserId` (PK, FK), `CreatedAt`.
* **`Reports`** — `Id` (PK), `ReporterId` (FK), `PostId` or `CommentId` (exactly one FK), `Reason`, `Note`, `Status`, `CreatedAt`, `ClosingActionId` (nullable FK). Two filtered unique indexes enforce one report per member per target, even after closure.
* **`ModerationActions`** — `Id` (PK), `AdminId` (FK), `Kind`, `TargetType`, `TargetId`, `Reason`, `Note`, `ReviewedImageKey` (internal), `CreatedAt`, `ReversesActionId` (nullable FK). Each reversal adds a history entry and retains the original decision.

> **Bans** — `AppUser.IsBanned` blocks login and authenticated writes and hides the member's profile, avatar, posts, comments and likes. A ban updates the Identity security stamp. Existing sessions can take up to one minute to expire. Unbanning preserves separate removal decisions.

### Domain Enums (`TightLines.Core`)
* **`VisibilityLevel`:** `Private`, `Friends`, `Followers`, `Public`. One enum type shared by `AppUser.ProfileVisibility` and `Post.Visibility`; they are separate properties, so a user with a public profile can still publish a private post.
* **`ImageReviewStatus`:** `NotRequired`, `Pending`, `Approved`, `Rejected`.
* **`ModerationStatus`** — `Active`, `AutoHidden`, `Removed`. Posts and comments use the same `ModerationRules.AutoHideThreshold`.
* **`ModerationReason`** — `Spam`, `Harassment`, `Inappropriate`, `Misleading`, `Unrelated`, `Other`. Available reasons depend on the action.
* **`ModerationTarget`** — `Post`, `Comment`, `User`.
* **`ModerationActionKind`** — `ApprovePhoto`, `RejectPhoto`, `Remove`, `Dismiss`, `Ban`, `ReturnToReview`, `Restore`, `Unban`. Older history entries may also contain `Reopen`.
* **`FriendshipStatus`:** `Pending`, `Accepted`.
* **`ReportStatus`:** `Open`, `Resolved`, `Dismissed`.

---

## 7. Accessibility (WCAG 2.1 Level AA)
* **Keyboard:** All features usable via keyboard alone; visible focus styles; logical tab order; focus managed on view changes and form errors.
* **Images:** Encourage an optional photo description (`ImageAltText`). When absent, provide context using the author and any species and location supplied.
* **Color & Labels:** Required fields marked with visible `"required"` text (not color alone); minimum 4.5:1 text contrast; semantic HTML, explicit `<label>` elements, and `aria-label` on icon-only controls.
* **Targets:** Buttons, menu items, and interactive controls sized for easy clicking.
* **Verification:** Manual keyboard navigation, DevTools, and Lighthouse checks during development; automated `axe-core` + Playwright checks if time allows.

---

## 8. Test Strategy
* **Unit tests (`TightLines.Core.Tests`, TDD):** xUnit (+ NSubstitute if needed) for visibility rules (visibility levels, follows, friends, blocks), image review transitions, and report/auto-hide limits with no database.
* **Integration tests (`TightLines.Web.Tests`):** xUnit against a real PostgreSQL test database in Docker, verifying EF Core visibility queries, protected image access, auth/role guards, and DB constraints (e.g. one report per user per post).
* **Manual UI & a11y testing:** Browser walkthroughs of auth, posts, social actions, admin queues, keyboard navigation, and Lighthouse.
* **CI:** GitHub Actions builds and runs all automated tests on every push.

---

## 9. Sprint Roadmap (6 Weeks)
*Story point scale: 1 SP ≈ ½ day, 3 SP ≈ 1 day, 5 SP ≈ ½ week, 8 SP ≈ 1 week.*

### Sprint 1 — Weeks 1–2 (15 SP)
* [x] **3 SP:** Finish project plan and documentation.
* [x] **3 SP:** Set up GitHub repo, GitHub Actions, Docker Compose, and ASP.NET Core + Vue scaffolding.
* [x] **1 SP:** Set up EF Core, `AppDbContext`, and ASP.NET Core Identity.
* [x] **3 SP:** Begin TDD for `TightLines.Core` and build unit tests *(visibility rules, `02-profiles`)*.
* [x] **5 SP:** Build sign-up, login *(`01-auth`)*, and user profiles with visibility settings, including route-change focus management in `router.afterEach` *(`02-profiles`)*.

### Sprint 2 — Weeks 3–4 (16 SP)
* [x] **5 SP:** Build endpoints for publishing posts, likes, and comments (including protected image uploads).
* [x] **3 SP:** Implement follows, friend requests, and blocking (including removing existing follows & friendships). See [03-social](03-social.md).
* [x] **3 SP:** Build personal feeds & public gallery + PostgreSQL integration tests for visibility & image access.
* [x] **5 SP:** Build Vue frontend for main features (posts, feeds, social actions).

### Sprint 3 — Weeks 5–6 (15 SP)
* [x] **3 SP** — Implement photo review, post and comment reporting, and automatic hiding with Core and PostgreSQL integration tests.
* [x] **5 SP** — Build the admin panel and endpoints for photo review, grouped reports, bans, history and reversals. See [07-moderation](07-moderation.md).
* [ ] **3 SP** — Run manual UI, keyboard, DevTools and Lighthouse accessibility checks and fix issues. Include the [member and admin walkthrough](07-moderation.md#d-member-and-admin-ui) against the running API.
* [ ] **3 SP:** Deploy MVP to a test environment (container host, managed PostgreSQL, persistent disk storage for images) and verify the live build.
* [ ] **1 SP:** Add demo seed data and write `README.md` with clear setup steps.

### Backlog (After MVP)
* **3 SP:** Filter public gallery by species or location.
* **5 SP:** Multiple images per post.
* **3 SP:** Add automated a11y tests (`axe-core` + Playwright).
* **Role management UI** (promote/demote admins). Not needed for the MVP: admins are config-seeded.
* **Missing photos in moderation** — Consider how moderators can resolve reports when a photo permanently fails to load.

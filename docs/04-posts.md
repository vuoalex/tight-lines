# Feature Spec: Posts & Images

Sprint 2 · [Project plan](project-plan.md) · [Profiles](02-profiles.md) · [Social relationships](03-social.md)

## 1. Scope and decisions

An angler can share any part of a fishing trip, from a catch to a campfire by the lake. Each post has a chosen audience and contains text, one photo or both. Date, location, species and weight are optional. A member can keep a private fishing log even with a public profile.

| Decision | MVP behavior | Reason |
|---|---|---|
| Default audience | Preselect the author's current profile visibility for each new post. Allow an override. | The editor starts with the audience the angler chose in Settings. |
| Avatars | Show avatars to guests and members at every profile visibility level. Honor blocks in either direction. | The avatar identifies the angler alongside the handle on full and restricted profiles. |
| Pending or rejected Public photo | Use the author's current profile audience for the whole post, capped at Followers. | Friends and followers can see eligible posts during review without releasing them to the gallery or guests. |
| Editing an approved post | Keep approval while the same image stays Public. Replacing it or moving an image post back to Public starts a new review. | Correcting a weight or description should be immediate. Approval belongs to the reviewed photo. |
| Upload | Submit the post and photo in one multipart form. | A failed photo upload cannot accidentally publish a text-only Public post. |
| Image limits | One static JPEG, PNG or WebP up to 5 MiB and 24 megapixels. Store a resized WebP with metadata removed. | Bound processing and storage, and protect fishing spots recorded by phone cameras. |

This spec covers post details, the editor, protected image reads and a small avatar step using the same upload code as planned in [02-profiles §1](02-profiles.md). Likes and comments belong in `05-interactions.md`. The gallery, personal feed, profile post lists and infinite scrolling belong in `06-feeds.md`. Sprint 3 adds the moderation queues and decisions. Multiple photos remain in the backlog.

## 2. Who can see a post?

Use the same decision for `GET /api/posts/{id}` and `GET /api/posts/{id}/image`. Re-evaluate it on every request. Knowing the post ID or having opened a photo before grants no access.

1. **Moderation comes first.** Only `Active` posts are available through normal routes. Return `404` for `AutoHidden` and `Removed`, including for the author. Normal edits cannot restore them. Admin review will have its own authorized routes.
2. **Determine the current audience.** Normally use the post's own visibility. For a Public photo marked `Pending` or `Rejected`, use the temporary audience below for the entire post, including its text, date, location, catch details and image. Require `NotRequired` for posts without a photo and for non-public posts. Reject inconsistent or unknown states.
3. **Check access** with `VisibilityRules.CanView(currentAudience, viewer)`. The owner qualifies. If the viewer blocked the author or the author blocked the viewer, return `404`. Admins use the same rules as members here.
4. **For image reads**, also require an image key and a readable file. Return `404` for a missing image. Never send the key, original filename or disk path to the browser.

Do the filtering in PostgreSQL before projecting any content. Reuse `SocialQueries.BlockedInEitherDirection` for signed-in viewers. Keep the query composable so feeds can filter before applying a page size.

| Active post | Owner | Accepted friend | Follower only | Other member | Guest |
|---|---|---|---|---|---|
| Private | Yes | — | — | — | — |
| Friends | Yes | Yes | — | — | — |
| Followers | Yes | Yes | Yes | — | — |
| Public, no photo or approved photo | Yes | Yes | Yes | Yes | Yes |
| Public, pending or rejected photo, Private profile | Yes | — | — | — | — |
| Public, pending or rejected photo, Friends profile | Yes | Yes | — | — | — |
| Public, pending or rejected photo, Followers profile | Yes | Yes | Yes | — | — |
| Public, pending or rejected photo, Public profile | Yes | Yes | Yes | — | — |

The table assumes no block. A pending friendship grants no access. A follower is someone who follows the author. The reverse direction alone grants nothing.

**During review and after rejection.** Keep `Post.Visibility = Public` and calculate the temporary audience from the current profile on each read. If Alice changes her profile from Friends to Private, even her friends lose access to these posts. Switching back restores it. With a Public or Followers profile, any unblocked member can gain access by following Alice immediately. Guests cannot see the post until a moderator approves the photo. Revisit the treatment of rejected photos when building the moderation queue in Sprint 3.

**After approval.** The author's profile no longer limits the post. If Alice has a Private profile, a guest with the link sees her approved Public post, handle, display name and avatar. Her bio and profile post list stay hidden. A signed-in viewer blocked by Alice gets `404` for the post, photo and avatar. A signed-out visitor still has guest access to Public content.

**Later lists and interactions.** The gallery shows only Public posts with an approved photo. It excludes text-only posts, and all pending and rejected photos, even for the author. Personal feeds and direct links use the table above. A profile list also requires access to the profile. Other viewers lose access to existing likes and comments whenever the post becomes unavailable to them. Follow [03-social §6](03-social.md) for identity and count rules.

## 3. Creating, editing and deleting

### Input

When opening a new editor, load the signed-in member's own profile and preselect its `profileVisibility` once. Never overwrite a manual choice if the profile loads late. If loading fails, require the member to choose an audience. Editing always starts with the saved post visibility. The API stores the explicit choice on the post. Changing the profile later never rewrites that choice.

Trim outer whitespace and preserve line breaks in post text. Store missing or blank post text as `""` and other blank optional fields as null. Render user content as plain text.

| Field | Contract |
|---|---|
| `text` | Up to 2,000 characters after trimming. Required unless the saved post will have a photo. Trip and catch details alone are insufficient. |
| `visibility` | Required. Accept only `Private`, `Friends`, `Followers` or `Public`. Reject numeric values. |
| `species` | Optional free text, up to 80 characters. |
| `weight` | Optional kilograms, greater than zero, up to 9,999.999 kg. Accept up to three decimals and reject excess precision. Use a decimal point on the wire. |
| `location` | Optional free text, up to 120 characters. Show a reminder that everyone who sees the post can read this field. Never fill it from the image. |
| `eventDate` | Optional calendar date, `YYYY-MM-DD`. Preserve the chosen day without time-zone conversion. Reject invalid dates and dates after today in the angler's local calendar in the UI. |
| `image` | Optional single file, subject to §4. |
| `imageAltText` | Optional description of up to 250 characters with a photo. Omitted or blank means null. Clear when removing the photo. |

The server validates the calendar date independently. Allow up to tomorrow UTC to accommodate anglers ahead of UTC without collecting their time zone. The event date never changes the publication order.

### Image actions and review

On create, infer the action from the presence of a file. On edit, require an explicit `imageAction` to distinguish keeping a photo from removing it. Send all editable post fields on each save.

| Edit action | Required input | Result |
|---|---|---|
| `Keep` | No file. Send the current description to keep it. | Retain the current file, or remain text-only. Allow correcting alt text. |
| `Replace` | One new file, optionally with its own description. | Add a first photo or replace the previous one with a new storage key. |
| `Remove` | Existing photo and nonblank post text. No file or alt text. | Clear the key and alt text. |

Reject contradictory combinations, multiple files and alt text without a photo. Compute the next review status on the server in this order.

| Result of the save | Next `ImageReviewStatus` |
|---|---|
| No photo, or visibility is Private, Friends or Followers | `NotRequired` |
| Public with a new or replacement photo | `Pending` |
| Existing photo moves from a narrower audience to Public | `Pending` |
| Public stays Public and keeps the same photo | Preserve `Pending`, `Approved` or `Rejected` |

For example, replacing an approved Public photo immediately restricts the whole post to the temporary audience in §2. There is no older public copy. Removing the photo publishes the remaining Public text immediately. Explain both outcomes before saving.

Rejection applies to public distribution of the image. The author can replace it, remove it or share the post with a narrower audience. Switching back to Public always requires fresh approval. A text edit alone cannot clear a rejection. A moderation removal overrides every image decision.

### Persistence and competing edits

Add a `Post` entity and one `AddPosts` migration. Use the existing snake_case and string enum conventions.

* `Id` is an integer key. `AuthorId` references `users.id` and comes from the authenticated identity. Store the fields above with `Weight` as `numeric(7,3)` and `EventDate` as a nullable PostgreSQL `date`.
* Store nullable `ImageKey` and `ImageAltText`. In PostgreSQL, allow a photo without a description but reject a description without a photo. Enforce positive weight when present and the valid combinations of visibility, photo presence and review status.
* Set `ModerationStatus` to `Active` on create. Only moderation code can change it. Set `CreatedAt` in UTC, leave `UpdatedAt` null until the first author edit, and preserve `CreatedAt` through edits. Order future lists by `CreatedAt DESC, Id DESC` to break ties. Index those columns globally and with `AuthorId` first.
* Use an integer `Version` starting at 1 as an EF concurrency token. Require the version the owner last read on update and delete. Increment on every post update, including future review decisions. A stale write returns `409` while the post is still available to the owner. Likes, comments and reads leave the post version unchanged.
* Hard-delete an active post after owner confirmation. When likes and comments arrive, cascade deletion to those rows. Retain the post ID and interactions on ordinary edits. Never reuse a previous image key.

For example, the owner opens version 3 in two tabs. The first tab makes the post Private and saves version 4. The second tab corrects the weight on its old Public copy. Rejecting that save prevents the second tab from accidentally making the post Public again.

Sprint 3 review actions must send the version the moderator actually viewed. If the author replaces the photo while a moderator is looking at it, require a fresh review before approval. Loading the latest version only when the moderator clicks Approve would risk approving an unseen photo.

## 4. Image processing and storage

Keep ImageSharp in `TightLines.Web`, with its version pinned in `backend/Directory.Packages.props`. Share the processing code between avatar and post uploads. Keep `IImageStorageService` responsible for storing, opening and deleting files under `Storage:UploadsPath` outside `wwwroot`.

1. Authenticate and check ownership before processing. Limit multipart requests to 6 MiB including form overhead and each image to 5 MiB (5,242,880 bytes). Reject empty files. Determine the format from the bytes and reject corrupt, unsupported or multi-frame content. Ignore the submitted filename and MIME type when choosing how to decode and store the file.
2. Check dimensions before full decoding. Require at most 24,000,000 pixels and 10,000 pixels on either side. Use bounded decoding and stop on cancellation.
3. Apply orientation before stripping metadata. Fit the image inside 2,048 × 2,048 pixels for post photos or 256 × 256 for avatars. Keep aspect ratio and avoid upscaling. Encode a new WebP at quality 85 without EXIF, GPS, XMP, IPTC or embedded thumbnails. Persist only this output with a generated `.webp` key.
4. Save the new file before committing the database change. On a confirmed rollback or stale write, delete only the new file. After a successful replacement, removal or post deletion, delete the superseded file. If the commit outcome is uncertain, log the failure and leave both files in place. This can leave an unused file on disk, but protects the image the database still references.
5. Log cleanup failures for retry without turning a committed save into a failed response. Keep orphaned files unreachable through the API. A scheduled cleanup job can wait until after the MVP.

Serve authorized images as `image/webp` with `Cache-Control: no-store`. Use the same cache policy for viewer-specific post responses. A new request after a block or audience change must check current access. An already downloaded copy cannot be recalled.

### Avatar step

Use the existing `AppUser.AvatarKey`. Support `PUT /api/profiles/me/avatar` with one `image` and `DELETE /api/profiles/me/avatar` for the owner. Return `204` and refresh the profile. Bind `IFormFileCollection` so ASP.NET Core handles form parsing and antiforgery validation, then require exactly one file named `image`. Avatars bypass post review.

Add nullable `avatarUrl` to both full and restricted profile responses. Guests and members can see an avatar even when the profile is Private. On `GET /api/profiles/{handle}/avatar`, return `404` for an unknown handle, missing avatar or a block in either direction. Keep anonymous likes anonymous, including the avatar, as specified in [03-social §6](03-social.md).

Keep the decorative placeholder beside the handle for missing files and failed loads. Give Settings independent upload and remove controls that preserve unsaved profile edits. Tell the owner before upload that their avatar is public even on a Private profile.

## 5. HTTP contract

Use one multipart write for the post and its optional photo. Keep the separate image path for reads. This removes the gap between creating a post and submitting its photo.

| Method and path | Access | Success |
|---|---|---|
| `POST /api/posts` | Member | `201`, post response and `Location: /api/posts/{id}` |
| `GET /api/posts/{id}` | §2, including guests | `200`, post response |
| `PUT /api/posts/{id}` | Owner of an active post | `200`, updated post response |
| `DELETE /api/posts/{id}?version={version}` | Owner of an active post | `204` |
| `GET /api/posts/{id}/image` | §2, including guests | `200`, image stream |

**Form protection.** The JSON-only assumption in [01-auth §2](01-auth.md) changes for multipart writes. Register ASP.NET Core antiforgery with `AddAntiforgery` and run `UseAntiforgery` after authentication and authorization. An authenticated `GET /api/auth/antiforgery` uses `GetAndStoreTokens` and returns `{ requestToken }` with `Cache-Control: no-store`. Fetch a fresh token before submitting a form and send it in the configured `X-CSRF-TOKEN` header with the same-origin cookie. Validate it on post and avatar form submissions, including text-only forms. See [ASP.NET Core antiforgery guidance](https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-10.0).

**Response.** Return `id`, `author: { id, handle, displayName, avatarUrl }`, `isOwner`, `text`, `visibility`, `species`, `weight`, `location`, `eventDate`, `imageUrl`, `imageAltText`, `createdAt` and `updatedAt`. Return `text: ""` for photo-only posts and null for other absent optional values. Only the owner receives `version` and `imageReviewStatus`. Use a relative API URL for the image. Keep the author summary independent of private profile fields. Everyone also receives `likeCount`, `likedByMe` and `commentCount` as specified in [05-interactions §4](05-interactions.md#4-api-contract).

**Failures.** Use the existing ProblemDetails conventions and camelCase form errors.

| Status | Meaning |
|---|---|
| `400` | Invalid fields, image content, version format or antiforgery token |
| `401` | Guest attempts a member action |
| `404` | Missing or inaccessible content, including another member's edit or delete attempt |
| `409` | Stale owner version. Reload before resubmitting. |
| `413` | File or request exceeds the byte limit |
| `404` or `415` | Wrong content type for a multipart endpoint. ASP.NET Core routing can send the request to the API catchall. |

## 6. Vue behavior

* Add typed wrappers under `frontend/src/api/`. Pass `FormData` through `apiFetch` and let the browser supply the multipart boundary. Use relative image URLs in `<img>` elements.
* **New post** (`/posts/new`) is available from the signed-in navigation. **Edit post** (`/posts/:id/edit`) uses the same editor populated from the owner response. Guard both routes and reject an edit view without ownership. Explain each audience, including that friends qualify for Followers posts and anyone can see a released Public post even if the profile is Private.
* Mark the story as required only when there is no photo. Update the label and hint when the author adds, removes or restores a photo.
* Show **Date** and **Location** on every post form. Place only **Species** and **Weight** in the optional **Catch details** section. Start it collapsed unless the post already has a species or weight. Expand it when either field has a validation error. Collapsing the section preserves both values.
* Show the current image, a local preview for a replacement, and clear controls to remove or undo a selection. Offer **Describe your photo (optional)** with an example and explain when the gallery uses it as a caption. Clear the description on replacement. Use the full description as alt text when available. Otherwise identify the author and include species and location if present. Never infer what the photo depicts. Revoke preview URLs when replaced or unmounted. Before saving a Public photo that needs review, explain who can see it now and that anyone can see it after approval. In Settings, explain that changing profile visibility can change access to pending and rejected Public posts.
* Prevent duplicate submits, keep input after validation errors and focus the first invalid field. On conflict, preserve the draft and offer to reload the latest version with a warning about discarding edits. Never silently retry a stale update.
* **Post details** (`/posts/:id`) show the author link, publication time and edited indicator. Show the story, photo with alt text, date, location and catch details when present. Only the owner sees **Edit**, **Delete**, the “Awaiting review” or “Photo rejected” label and recovery options. Refresh the image after replacement even when the path stays the same.
* After create or edit, navigate to the saved post. Confirm deletion and return to the owner's profile on success. Use a generic unavailable view for `404`. On logout, account change or post ID change, clear previous content and previews, then ignore responses for the old viewer or route.
* Use explicit labels, visible “required” text, keyboard-accessible controls and visible focus. Announce success via `role="status"` and errors via `role="alert"`. Restore focus after canceling deletion.

## 7. Implementation order and verification

### A. Core — `feat(core): define post visibility and image review rules`

Use TDD for the audience matrix, both block directions, moderation precedence and every review transition. Cover all four profile levels with both pending and rejected photos. Compose the existing `VisibilityRules.CanView` with the post-specific checks. Keep policy independent of EF, HTTP, storage and ImageSharp.

### B. Web — `feat(images): process uploads and protect profile avatars`

Add the shared processing code, antiforgery support and avatar endpoints. Test real JPEG, PNG and WebP files, orientation, removal of GPS metadata, output dimensions, malformed inputs, animation and limits. Verify missing or wrong-session tokens fail without saving a file. Verify guest avatar access across all profile levels and direct avatar denial for signed-in viewers after a block in either direction.

### C. Web — `feat(posts): add posts and protected photo access`

Add the migration, reusable EF visibility query and post endpoints. Use `TightLinesWebFactory`, PostgreSQL, separate clients and isolated temporary uploads.

1. Compare EF results with the Core matrix for guest, stranger, follower in each direction, pending friend, accepted friend, owner, blocked viewer and admin. Test post and image URLs independently. Seed approved, rejected and moderated states in test fixtures until Sprint 3.
2. Exercise create, edit, replace, remove and delete. Allow creating, keeping and replacing a photo without text. Reject removing the only photo without adding text and verify the saved post is unchanged. Verify validation boundaries, author identity, unchanged publication order, stale writes and failed non-owner writes. Check the stored review status after each transition. Reject missing antiforgery tokens even on a text-only create or edit.
3. Open an approved image, then block, unfollow, unfriend or narrow the audience. Reuse the same URL and verify access follows the new relationship. Check that profile privacy alone leaves an approved Public post readable.
4. Force a failed upload and a database failure after storage. Verify no partial post, no loss of the original photo and cleanup of the unused replacement. Verify a missing file returns `404`.
5. Change profile visibility while a Public photo is pending or rejected. Verify the post and photo follow the current audience without changing the saved visibility or review status. Approve a pending photo and confirm guest access even on a Private profile.

### D. Vue — `feat(posts): add the post editor, post details and avatar controls`

Walk through the editor with the keyboard and two accounts. Start with a Friends profile. Verify the new editor preselects Friends, override it to Public and save a photo without a description or story. Confirm a friend can open the pending post and a guest cannot. Change the profile to Private and verify the friend loses access. Reopen the editor, check that Public is still selected, remove the photo and verify text becomes required. Add text, save and open the post as a guest. Check the fallback alt text, adding and clearing a description, upload errors, stale edits, logout during a request, delete confirmation and avatar fallback.

Run `dotnet test TightLines.slnx` from `backend/` and `npm run lint` and `npm run build` from `frontend/`. Keep commits independently green and ask for approval before each commit.

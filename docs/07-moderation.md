# Feature Spec: Moderation

Sprint 3 · [Project plan](project-plan.md) · [Auth](01-auth.md) · [Posts](04-posts.md) · [Interactions](05-interactions.md) · [Feeds](06-feeds.md)

## 1. Scope and decisions

Members can report a post or comment they can see. Admins review Public photos, handle reports, ban authors and reverse decisions. Use the existing `/admin` page with three tabs.

| Tab | One entry per | Actions |
|---|---|---|
| Photo review | Pending Public photo | Approve, reject or remove the whole post |
| Reports | Post or comment with open reports | Dismiss reports, remove content or ban its author |
| History | Moderator action | Return a photo to review, restore content or unban |

Keep three decisions independent. Photo review determines whether a Public post can reach its full audience. Content moderation determines whether the post or comment is available at all. A ban hides an account's contributions without rewriting those decisions.

Leave appeals, email notifications, configurable thresholds, role management and a separate user dashboard for later.

## 2. Reporting and automatic hiding

Only signed-in members can report. Reuse `VisiblePosts(viewerId)` and the shared visible-comment query from [05-interactions §2](05-interactions.md). The comment must belong to the requested post. Check access again on submission. Members cannot report their own content. A post owner can report another member's comment on their post.

1. Choose a reason and optionally explain it. Submit one report per member per target. Submitting again while the target is visible succeeds without creating another report or changing the first one.
2. Show the target in **Reports** after the first report. Show one row per target with its author, moderation status and open report count. Open the row to review the content and read all reasons, notes and timestamps together. A moderator can act immediately.
3. At **10 distinct open reports**, change `Active` to `AutoHidden` in the same transaction. Use one named Core constant for posts and comments. Never auto-ban an author.
4. **Dismiss** closes all open reports on that target as `Dismissed`. Return an auto-hidden target to `Active`. **Remove** sets it to `Removed` and closes open reports as `Resolved`. Closed reports do not count. Dismissal is final. Members who already reported the item cannot report it again. Other members can still report it. Reports follow a post through edits. Show the current version and the usual edited indicator in the details view.

A hidden post disappears from every ordinary route, including the author's view, photo URL, interactions and lists. A hidden comment disappears from discussion and comment counts only. Neither its reports nor its status affect the parent post. Ordinary edits cannot restore moderated content. Use the existing unavailable response for inaccessible targets.

**Example.** Nine members report a comment. A second submission by one of them leaves nine reports. The tenth distinct member hides the comment. Dismissing all ten restores it, subject to normal visibility and blocks. A new report from an eleventh member starts the count at one.

### Reasons

| Action | Choices |
|---|---|
| Report a post or comment, remove content or ban an author | `Spam`, `Harassment`, `Inappropriate`, `Misleading`, `Other` |
| Reject a Public photo | `Inappropriate`, `Unrelated`, `Spam`, `Other` |

Use plain labels such as “Spam or advertising” and “Unrelated to fishing or outdoor activities”. A campfire on a fishing trip belongs in the gallery. No catch or species is required.

Require a reason for these actions. Trim the optional note, limit it to 500 characters and require a nonblank note for **Other**. Render it as plain text. Approvals, dismissals and reversals need no explanation. Only photo rejection feedback is shared with the author. Make that clear to the moderator before submission. Never show reporters' identities or notes to the author.

## 3. Photo review, bans and reversals

### Public photos

Queue only `Active` Public posts with a current `Pending` photo and an unbanned author. Keep the existing [temporary audience](04-posts.md#2-who-can-see-a-post) while pending or rejected.

* **Approve** releases the post to its Public audience and gallery at its original publication time. Normal blocks still apply.
* **Reject** limits distribution. Show the reason and any note to the owner on post details. They can replace the photo, remove it and supply text, or choose a smaller audience. A text or description edit alone preserves the decision.
* **Remove post** hides the entire post from everyone on ordinary routes. Use this for content unsafe even for the temporary audience. It also resolves any open reports against that post.

A replacement, photo removal or move away from Public clears any previous rejection feedback. Returning to Public with a photo starts a new review. Never carry approval over to a replacement. No description is required for review.

### Account bans

Offer **Ban author** from the reported item. For a comment this means the commenter. Derive the author on the server. Disallow banning yourself or any Admin. Show the handle and consequences before confirmation.

* Set `AppUser.IsBanned`. Reject login using the existing generic failure response. Update the Identity security stamp on ban and set its validation interval to one minute as planned in [Sprint 3](project-plan.md). The cookie can take up to that interval to expire. Enforce the ban on authenticated writes even during that window.
* Hide profiles, avatars, posts, photos and comments from ordinary reads. Exclude banned accounts from likes, including totals and anonymous counts, and from member lists and relationship counts. Reject social actions against them. Preserve relationship, block and interaction rows.
* Keep the report group available for a separate decision about the content. **Ban author** alone leaves the reports open. Clearly mark a banned author in the queue.
* Unbanning allows a fresh login. Apply today's visibility, block, review and moderation rules to the preserved rows. Never revive deleted content or independently removed posts and comments.

### History

Record each successful moderator action with the acting admin, UTC time, action, target type and ID, reason and note where applicable. Keep the original entry when recording a reversal. Show the usual reversal for each decision unless it has already been reversed. Dismissals and reversals have no further action.

| Earlier decision | Available action | Effect |
|---|---|---|
| Approve or reject | Return to review | Set the same Public photo to `Pending` and clear rejection feedback. |
| Remove post or comment | Restore | Return the target to `Active`. Its resolved reports stay closed. |
| Ban | Unban | Clear `IsBanned` without changing individual moderation decisions. |

Check the target and its current state when the admin submits the reversal. A button can be stale. Return `409` if the action no longer applies or `404` if the target is gone. An old decision cannot undo a later one, apply to a replacement photo or recreate deleted content. Keep history without copying deleted text or images.

**Example.** An admin bans Alice and removes one of her posts. Unbanning Alice restores her otherwise visible contributions. The removed post stays hidden until an admin explicitly restores it.

## 4. Storage and consistency

Keep reason validation, the threshold and state transitions in `TightLines.Core`. Use EF Core directly in `TightLines.Web`. Reuse `Post.ModerationStatus`, `Post.ImageReviewStatus` and the existing post version.

| Change | Purpose |
|---|---|
| `AppUser.IsBanned` | Default false. Keep bans separate from temporary password lockouts. |
| `Comment.ModerationStatus` | Default `Active`. Reuse the post moderation enum. |
| `reports` | Integer ID, reporter ID, nullable post and comment IDs, reason, note, status, UTC creation time and nullable closing action ID. |
| `moderation_actions` | Integer ID and the history fields in §3. Link a reversal to the decision it reverses. Keep the reviewed photo identifier internal. |

* Require exactly one target per report. For a comment, store only the comment ID and derive the parent. Use two filtered unique indexes on reporter plus target. Index open reports for grouping. Cascade normal post and comment deletion to their reports. Moderator removal preserves the rows and stored photo.
* Link every report closed together to one action. That action supplies the reviewer and review time. Use the current rejection action for owner feedback. Store its ID on the post only while the same rejection applies.
* Save the decision, history entry and affected rows in one transaction. Lock the post or comment during reporting, moderation and reversals so concurrent submissions cannot miss the threshold. For bans and unbans, use Identity’s concurrency checks when updating the security stamp. Resolve duplicate submissions via the unique indexes. Return `404` if the target was deleted.
* Increment `Post.Version` on a review or post moderation state change. Leave `CreatedAt` and `UpdatedAt` alone. Require the version shown to the moderator before deciding on a post. Verify the current photo, status and version again when acting. An edit in a second tab must never result in approval of an unseen replacement.
* Apply ordinary visibility filters in SQL before paging and counting. Admins browsing ordinary routes have the same limits as members. Use separate Admin-only queries for the queues, including reported content that is private, blocked, banned or auto-hidden. Limit these exceptions to the specific item under review.

## 5. HTTP contract

Use the existing same-origin cookie and JSON write conventions. Derive the actor from the signed-in user. Validate named enum values and reject numeric alternatives. Report endpoints accept `{ reason, note? }` and return `204`.

| Member action | Route |
|---|---|
| Report post | `POST /api/posts/{postId}/reports` |
| Report comment | `POST /api/posts/{postId}/comments/{commentId}/reports` |

Extend the existing `AuthPolicies.Admin` group under `/api/admin`. Apply `WithNoStore()` to the group so all moderation responses, including photos, send `Cache-Control: no-store`. Keep the ping smoke test. Register `AdminPhotoEndpoints`, `AdminReportEndpoints` and `AdminHistoryEndpoints` on that group. Keep shared EF queries and row locks in `Data/ModerationQueries.cs`. Use fixed route values `posts` and `comments` for `{kind}` in the reports queue.

| Method and relative path | Contract |
|---|---|
| `GET /images/pending` | Pending post ID, version, author, text and optional details, description, admin photo URL and creation time. |
| `GET /images/{postId}?version=…` | Stream the current photo only for a pending review or a post with open reports. Require matching version. Use `IImageStorageService`. |
| `POST /images/{postId}/approve` or `/reject` | Send `{ version }`. Rejection also requires a reason and accepts a note. |
| `POST /images/{postId}/remove` | Hide the entire pending post using `{ version, reason, note? }`. |
| `GET /reports` | One summary per target with `kind`, `id`, `handle`, `isBanned`, `moderationStatus`, `openCount` and `oldest` (the first open report time). |
| `GET /reports/{kind}/{id}` | Return `{ target, items }`. Include current content and author details, the post version for posts, and all open reports newest first with reason, note and time. Omit reporter identities. No cursor or reason totals. |
| `POST /reports/{kind}/{id}/dismiss`, `/remove` or `/ban` | Require an open group. Send the reviewed version for posts. Removal and ban require a reason and accept a note. |
| `GET /history` | Actions, actor, time, target, reason, note, post version where applicable and suggested reversal if any. Skip eligibility checks until submission. |
| `POST /history/{actionId}/return-to-review`, `/restore` or `/unban` | Apply the named reversal in §3 after checking eligibility. Send `{ version }` for photo review. Restore and unban need no body. |

Return `{ items, nextCursor }` for the photo queue, report queue and history only. Reuse the [feed cursor](06-feeds.md#3-api-contract) and 20-item page size. Show oldest pending posts first by creation time and ID. Order report groups by their oldest open report time, breaking ties by the lowest open report ID in the group. Show history newest first. Show **Load more** when another page exists.

Return `204` on successful admin writes, `400` for invalid fields or self-reports, `401` for guests, `403` for missing Admin rights or protected ban targets, `404` for unavailable items and `409` for stale decisions. Never expose storage keys or internal notes in ordinary responses. Only the owner receives `imageRejection: { reason, note }` on a currently rejected post.

## 6. Vue behavior

* Add **Report post** to post details, including the shared dialog, and **Report comment** next to eligible comments. Hide the controls for guests and the author's own content. Reuse one labeled form. Keep it open on validation errors and announce success without revealing counts. After success refresh the post or discussion and discard stale saved lists in case this report hid the target.
* Replace the `/admin` placeholder. Keep `requiresAdmin` and the existing navigation link. Give each tab loading, empty, retry and paging states. Show the current audience and review state when reviewing a photo. Explain the difference between rejection and removal before confirming.
* Open a report group to read the content and all reports together. Confirm dismissal is final before submitting it.
* Confirm destructive decisions with the affected item or handle. Disable repeat submits. On success refresh the affected queue and invalidate saved post lists. On `404` or `409`, explain what changed and reload the affected entry or queue. Do not retry decisions automatically.
* Use keyboard-operable controls, visible focus, explicit labels and live status messages. Return focus to the trigger after cancellation, or the next item or section heading when an entry disappears.

## 7. Changes to earlier specs

* [Project plan](project-plan.md) and [auth](01-auth.md) gain the routes in §5, grouped reports, reversals, persistent bans and the real admin page.
* [Profiles](02-profiles.md) and [social](03-social.md) exclude banned accounts while retaining their rows.
* [Posts](04-posts.md) and [feeds](06-feeds.md) add owner rejection feedback, admin review access and the ban filter. Ordinary routes keep all existing audience restrictions.
* [Interactions](05-interactions.md) adds comment reporting and moderation. A banned member's likes stop counting. Blocking alone still anonymizes likes without changing the total.

## 8. Implementation order and verification

### A. Rules and storage

Start with xUnit tests for reason validation, the auto-hide threshold, dismissal and legal reversals. Add the entities, constraints and migration. Check that existing accounts and comments remain active.

### B. Member reports and visibility

Implement both report routes and the shared query filters. Verify duplicate reports, invisible targets and the report that reaches the threshold in PostgreSQL. Check the post, protected photo and lists together. For a hidden comment verify the discussion and count change while the parent remains visible.

### C. Admin decisions and history

Extend the admin endpoints. Test guest and member denial, review of a restricted photo, stale replacement, owner-only rejection feedback, grouped dismissal and fresh reports after dismissal. Check that the queue paginates whole groups and history rejects a stale reversal. Verify that banning hides contributions and blocks login, and that unbanning leaves a separately removed item hidden.

### D. Member and admin UI

Walk through reporting, reviewing and reversing decisions with a member and an admin. Verify a photo-only submission without a description, a rejected photo still visible to its temporary audience, and a removed post unavailable even by direct image URL. Repeat a decision from a stale tab. Check keyboard navigation and focus after a queue entry disappears.

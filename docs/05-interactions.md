# Feature Spec: Likes & Comments

Sprint 2 · [Project plan](project-plan.md) · [Social relationships](03-social.md) · [Posts](04-posts.md) · [Feeds](06-feeds.md)

## 1. Scope and decisions

Members can like, unlike and comment on any post they can open, including their own. Guests can read interactions on posts available to them. They must sign in to participate.

| Surface | Like button and count | Comment count | Discussion |
|---|---|---|---|
| Public gallery | Read-only count | Read-only count | Open the post |
| Personal feed and profile posts | Yes | Link to the discussion | Open the post |
| Post details | Yes | Yes | Read, write and delete comments |

* Each member has at most one like per post. Select the heart to like or unlike. Select the count to see who liked the post.
* Cards and post details show numbers only. Names appear in the liker dialog.
* Comments are plain text, newest first. The comment author and the post owner can delete a visible comment.
* Use **Load more** for comments and liker names. Keep infinite scrolling for the post lists.
* Leave comment editing, threaded replies, comment likes and attachments for after the MVP. Reporting and moderation belong to Sprint 3.

## 2. Who can see what?

### The post controls access

Start every interaction read and write with the post's current visibility for the viewer. Use `VisiblePosts(viewerId)` from [04-posts §2](04-posts.md). This covers blocks with the post author, moderation and the temporary audience of pending and rejected Public photos. Check again on every page request.

If the post becomes unavailable, return `404`. A previous like or comment grants no special access, so members can't delete their own comment while the post is unavailable to them. Keep the interactions through edits, audience changes and blocks. They become available again when the viewer qualifies. Deleting the post removes them permanently.

### Likes

Count every like on a visible post. Show the liker's identity only if the viewer can see that person's full profile under [02-profiles §2](02-profiles.md). Apply the rules at read time.

| Liker's profile | Who can see the name, besides the liker? |
|---|---|
| Public | Everyone, including guests |
| Followers | Followers and accepted friends |
| Friends | Accepted friends |
| Private | Nobody |

A block in either direction between the viewer and the liker hides the liker's identity at every profile level. Members can see their own like and identity even with a Private profile. The post owner gets no extra access to liker identities. Never send a hidden person's ID, handle, display name, avatar, individual like time or a cursor derived from their row.

### Comments

Show the commenter's name, handle, avatar and profile link even when their profile is restricted. The link still follows normal profile access rules. Explain this before submission, especially on Public posts. A comment follows the post's audience, which the post owner can change later.

Two kinds of block hide a comment. Exclude it from both the list and the count in either case.

| Block in either direction between | Comment hidden from |
|---|---|
| The viewer and the commenter | That viewer |
| The post owner and the commenter | Everyone, including guests |

The second rule stops a commenter from blocking the post owner to keep a comment the owner can neither see nor delete. It applies to comments only. Likes keep counting under the rules above.

Keep the row until someone deletes it. The comment reappears when the block is lifted. If both people have blocked each other, lifting just one block changes nothing.

**Example.** Alice likes and comments on Charlie's Public post. Bob blocks Alice. Bob still sees one like, with no identity, and zero comments. If Bob lifts the only block and Alice's profile is Private, he sees her signed comment again. Her like remains anonymous to him.

**Example.** Mallory likes and comments on Charlie's Public post, then blocks him. The comment disappears for everyone and the comment count drops for all viewers. The like still counts, and Charlie can't see who left it. If Mallory lifts the block, the comment returns and Charlie can delete it.

## 3. Storage and queries

Add two entities in `TightLines.Web` and one EF Core migration. Use integer user and post foreign keys and set `CreatedAt` on the server in UTC.

| Table | Columns | Keys and paging indexes |
|---|---|---|
| `likes` | `post_id`, `user_id`, `created_at` | Primary key `(post_id, user_id)`. Index `(post_id, created_at DESC, user_id DESC)`. |
| `comments` | `id`, `post_id`, `author_id`, `body`, `created_at` | Integer primary key `id`. Index `(post_id, created_at DESC, id DESC)`. |

* Cascade post deletion to both tables. Interaction writes leave the post's `Version`, `UpdatedAt`, review state and publication order unchanged.
* Store the trimmed comment body, 1–1,000 characters. Preserve internal line breaks. Derive the actor from the signed-in user. Never accept an author ID from the client.
* Reuse `BlockedInEitherDirection`, `FollowedBy` and `FriendsOf` in EF queries. Apply identity and comment filters in SQL before paging. Share one visible-comment filter between reads, counts and delete authorization. It covers both block rules in §2. The rule for the post owner also applies when the viewer is a guest.
* Calculate counts from the rows. Project the summary with the post query or batch it for the page. Avoid a database query or HTTP request per card. Load comment bodies and liker names only when needed.
* Read access, items and counts for a single page from one PostgreSQL snapshot (`RepeatableRead`). Each new page gets a fresh snapshot.
* On writes, check access before making the change and again when reading the resulting counts. Use a `ReadCommitted` transaction for the change and final check. If the post is unavailable at that check, roll back and return `404`.

## 4. API contract

All paths below are relative to `/api/posts/{id}`. Send `Cache-Control: no-store`. Reads require access to the post. Writes also require authentication.

| Method and path | Request | Success |
|---|---|---|
| `POST /like` | No body | `200` with the current `{ likeCount, likedByMe }` |
| `DELETE /like` | No body | `200` with the current `{ likeCount, likedByMe }` |
| `GET /likes?cursor={cursor}` | Optional cursor | `200` with `{ items, nextCursor, likeCount, anonymousCount }` |
| `GET /comments?cursor={cursor}` | Optional cursor | `200` with `{ items, nextCursor, commentCount }` |
| `POST /comments` | JSON `{ body }` | `201` with `{ comment, commentCount }` |
| `DELETE /comments/{commentId}` | No body | `200` with `{ commentCount }` |

Add the three summary fields directly to the existing `PostResponse` and frontend `Post` type. Return them consistently on post details, create, edit and all three post lists. Gallery cards read the viewer's counts from the same store as full cards. Guests always receive `likedByMe: false`.

```ts
interface InteractionSummary {
  likeCount: number;
  likedByMe: boolean;
  commentCount: number; // Only comments visible to this viewer.
}

interface PostComment {
  id: number;
  author: PostAuthor; // id, handle, displayName, avatarUrl
  body: string;
  createdAt: string;
  canDelete: boolean;
}
```

**Likes.** Both writes are idempotent. Repeating a like keeps its original timestamp. Unliking an absent like succeeds. Handle duplicate inserts using the composite key so simultaneous requests cannot produce two likes or a server error.

**Deleted posts.** If the post is deleted while a like or comment is being saved, handle the foreign key violation and return `404`.

**Liker pages.** Return only identifiable people as `PostAuthor[]`. Compute `anonymousCount` as the total likes minus all identities visible to this viewer, across every page. With 25 likes, 22 visible names and 20 names on page one, show **Load more** for the remaining two names and count only three anonymous likes.

**Comment pages.** Return `PostComment[]`. Set `canDelete` for the comment author or post owner. Enforce the same rule on the server and match both the post ID and comment ID. Hard-delete only the matching visible comment.

**Paging.** Omit the cursor for the first page. Return up to 20 visible items, ordered by `CreatedAt DESC`, then `Id DESC` for comments or `UserId DESC` for likes. Reuse the [feed cursor format](06-feeds.md#3-api-contract) with the appropriate tie-breaker. Fetch one extra visible row to determine whether to return a cursor from the last item sent. Return `nextCursor: null` at the end, including for empty lists.

| Status | Meaning |
|---|---|
| `400` | Invalid `body` or `cursor`. Return field errors using the existing validation format. |
| `401` | Guest attempts a write. |
| `404` | Post unavailable, or the comment to delete is missing, hidden, on another post or outside the caller's permission. |

## 5. Vue behavior

### Cards and post details

Share the interaction controls between full post cards and post details. Keep buttons and links outside the stretched post link. Give the heart a stable accessible name and expose its state with `aria-pressed`. Guests see counts and a sign-in link that returns them to the post.

* Disable the post's like and comment actions while one of its writes is pending, without moving focus. Apply the server's returned state on success. On failure keep the previous state, explain what happened and let the member retry.
* Open the liker list from a nonzero count. Use a labelled dialog with a close button, Escape support and focus restored to the trigger. Link visible people to their profiles. Show **Load more** while another page exists.
* Start the dialog with a summary that names the first two visible people, followed by the list of names and **Load more**. “Others” means everyone outside the names shown in the summary, whether visible or anonymous.
* Show `anonymousCount` on a separate line when it is above zero. It covers only people whose identity is hidden from this viewer. Never describe names that are visible but not loaded yet as anonymous.
* Link the comment count, including zero, to `/posts/{id}#comments`. Once the post renders, scroll to and focus the discussion heading. Coordinate with the router's normal page-heading focus so it doesn't move focus back to the top.

| Likes | Visible names | Summary | Anonymous line |
|---|---|---|---|
| 1 | 1 | “David liked this post.” | None |
| 2 | 2 | “David and Emma liked this post.” | None |
| 4 | 1 | “David and 3 others liked this post.” | “3 people's names aren't visible to you.” |
| 6 | 2 | “David, Emma and 4 others liked this post.” | “4 people's names aren't visible to you.” |
| 25 | 22 | “David, Emma and 23 others liked this post.” | “3 people's names aren't visible to you.” |
| 6 | 0 | “6 people liked this post.” | “6 people's names aren't visible to you.” |

Use singular wording for one like, one other person and one anonymous person.

### Discussion

Show a labelled, required textarea with a character counter for members. Explain “Anyone who can see this post can see your name and comment, even if your profile is private. The post owner can change who sees the post later.” Render comments as plain text with author and time.

* Load the first page on post details. Show an empty state when there are no visible comments. After **Load more**, focus the first new comment and announce how many were loaded. Keep earlier pages and offer **Try again** on failure.
* Prepend a successful comment once, clear the draft and announce success. Preserve the draft on validation and network errors. Never automatically resubmit a comment. An expired session clears the draft, because the page is rebuilt when the viewer changes.
* Show **Delete** only when `canDelete` is true. Confirm before deletion. On cancellation return focus to the button. After deletion move focus to a nearby comment or the discussion heading.
* A `404` on comment deletion can mean that just the comment disappeared. Request the first page of comments to check. If that succeeds, remove the missing comment and update the count. Keep the loaded pages and cursor.
* A `404` on any other interaction request, including that check, means the post is unavailable. Show the existing unavailable view on details and remove the card from active and saved lists. Move focus only if the removed card or its open liker dialog contained it. Go to the next card's heading link, or to the page heading if there is no next card.

### Keep the reader's place

The current `apiFetch` change handler clears all saved lists on every successful write. Exempt only interaction writes. Keep the existing invalidation rules for post, profile, avatar, relationship and account changes.

Keep the latest like state and counts per post in one shared store, `useInteractionsStore`. Every list page and post read adds to it, and a write updates only the fields it returned. Cards and post details show these values, so the active list, the saved copies in `usePostListsStore` and the open post always agree. Preserve the loaded pages, cursor, retry state, scroll position and focus target. Keep comment bodies and liker pages local to their views.

* **Finish writes across navigation.** Leaving the page must not cancel a like, unlike, new comment or deletion. Update the counts when the response arrives, even if Back has already restored the list. If the original view is gone, skip its messages, draft and focus changes.
* **Wait for pending changes.** If a write is already in progress on this post, wait for it to finish before requesting a discussion or liker page. If the write fails, still load the list unless the post or view is gone.
* **Allow one interaction write per post at a time.** Track it by post ID in the shared store, so that a card and the details page agree. Responses then arrive in order without extra versioning.
* **Keep newer state.** A read requested before a write finished may contain older values. Keep the fields returned by that write and use the rest of the read as usual.
* **Separate sessions.** When the signed-in user changes, cancel pending interaction requests and clear the shared store. This includes the same member logging out and back in. A late response, including a `401`, must not affect the new session. The server may still have saved the change, which then appears on the next load.

## 6. Changes to earlier specs

These specs are updated together with this one.

* **[Project plan](project-plan.md).** List all interaction routes in §5.
* **[03-social](03-social.md).** Add the comment rule for blocks with the post owner in §6. Place the name summary in the liker dialog and separate “others” from the anonymous count.
* **[04-posts](04-posts.md).** Add the three summary fields to the post response in §5.
* **[06-feeds](06-feeds.md).** Keep stored lists after likes and comments in §5, and cover focus when a card is removed.

## 7. Implementation order and verification

Keep each commit independently green. Use PostgreSQL integration tests for query and permission behavior, grouped like `FeedEndpointsTests.cs`. Verify the UI with a guest and signed-in members using a keyboard.

### A. Web — `feat(interactions): add likes and comments to posts`

Add the entities, configuration and migration. Verify that a member can like different posts, a duplicate like is rejected by the database and deleting one post removes only its own interactions.

### B. Web — `feat(likes): add like actions and visible liker lists`

Cover repeated writes, guest reads and denied writes. Check the profile audiences and both block directions on a third person's post. Verify anonymous counts across a page boundary and inspect the response for hidden identities.

### C. Web — `feat(comments): add paged discussions and comment deletion`

Test rejected blank and overlong comments, signed comments from Private profiles, both permitted deleters and an unrelated member. Verify that a block between the viewer and the commenter hides the comment only from that viewer. Verify that a block between the post owner and the commenter, in either direction, hides it from guests and other members too, in pages and counts, and leaves the like count unchanged. The owner can't delete it while it is hidden. Unblocking restores it. Check paging, and that losing access to the post closes its comments.

### D. Web and Vue — `feat(interactions): show post counts and like controls`

Extend post responses and add the shared controls and cache updates. Show counts as text until the corresponding views are ready in E. Compare counts on details, feed and profile cards for different viewers. Check that interactions leave post versions unchanged. Like a post several pages down, open it, unlike it and go Back. Verify the updated card, scroll position and focus without a first-page reload. Repeat with a slow like and go Back before it finishes. Log out during a slow like, log in as another member and verify that nothing from the first session appears. Like a card whose post has become unavailable and check focus both when it is inside the card and after moving it elsewhere.

### E. Vue — `feat(interactions): add discussions and the liker list`

Check the comment link, dialog, summary and anonymous wording from §5, manual paging, failed requests, posting and deletion. Delete a comment that is already gone and verify that the other loaded comments stay. Return to the feed after commenting and verify its count and position. Switch accounts and confirm no earlier viewer's names, drafts or like state remain. Open a gallery post, interact and go Back. Check the updated counts and restored position. Keep the counts read-only in the gallery.

With a slow connection, submit a comment, leave the post and return before the save finishes. Verify that the comment appears exactly once and agrees with the count. Repeat with a deletion. Like a post that already has a like and immediately open the liker dialog. Check that the names and total agree after the save, then repeat with a failed unlike.

Run `dotnet test TightLines.slnx` in `backend/` and `npm run lint` and `npm run build` in `frontend/` before calling implementation complete.

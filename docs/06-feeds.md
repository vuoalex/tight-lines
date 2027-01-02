# Feature Spec: Gallery, Personal Feed & Profile Posts

Sprint 2 · [Project plan](project-plan.md) · [Social relationships](03-social.md) · [Posts](04-posts.md)

## 1. Scope and decisions

Guests and members browse approved Public photos in the gallery. Members see posts from friends and people they follow in their personal feed. Each profile shows that angler's posts to viewers with access. All three lists share a post card, paging and the visibility query from [04-posts §2](04-posts.md).

| Decision | MVP behavior | Reason |
|---|---|---|
| Order | Newest first by publication time (`CreatedAt DESC, Id DESC`) in every list. | It is predictable, easy to test and already indexed. |
| Own posts | Shown on the owner's profile. Only approved Public photos appear in the gallery. Leave own posts out of the personal feed. | The profile is the member's own fishing log. |
| Text-only posts | Eligible for the feed and profile lists. Never included in the gallery. | A Public text post is immediately accessible by direct link. The gallery is for photos. |
| Paging | A cursor and 10 posts per page. The next page loads near the end of the list, with a **Load more** button as the fallback. | New posts cannot shift the pages. The button works without scrolling and doubles as retry. |
| Layout | A responsive photo grid in the gallery. One column of full cards in the feed and on profiles. | The gallery is for browsing photos. Text-only and photo posts read well together in one column. |
| Late approval | An approved photo post appears at its original publication time. | Follows the ordering in [04-posts §3](04-posts.md). Revisit in the moderation spec if reviews turn out to take days. |

**Discovery after the MVP.** Keep `/feed` chronological and relationship-based, with no “For you” tab in the MVP. An Explore page could later surface Public posts from outside a member's network, including text-only posts.

**Later.** Likes and comments belong in `05-interactions.md` and extend the card built here. Filtering by species or location is in the backlog. Defer thumbnails, user search, a “new posts” indicator and automatic refresh until after the MVP.

## 2. Which posts appear where?

Every list starts from `VisiblePosts` and narrows the result before paging. Check moderation and blocks in either direction on every page request. The feed and profile lists also honor the temporary audience for pending and rejected Public photos.

| List | Contains | Access to the list |
|---|---|---|
| Gallery | Active Public posts with an approved photo, excluding authors blocked in either direction | Everyone |
| Personal feed | Visible posts by people the viewer follows and by accepted friends | Members |
| Profile posts | Visible posts by that author | Anyone who can see the full profile |

| Active post by Bob | Gallery | Feed of Bob's follower | Feed of Bob's friend | Bob's own profile list |
|---|---|---|---|---|
| Private | — | — | — | Yes |
| Friends | — | — | Yes | Yes |
| Followers | — | Yes | Yes | Yes |
| Public, no photo | — | Yes | Yes | Yes |
| Public, approved photo | Yes | Yes | Yes | Yes |
| Public, pending or rejected photo | — | If his profile is Public or Followers | Unless his profile is Private | Yes |

The table assumes no block. `AutoHidden` and `Removed` posts appear in no list, including the author's own.

* **The gallery is the same for everyone apart from blocks.** Pending and rejected photos stay out, even for the author. Removing the photo from a Public post takes it out of the gallery and leaves its text publicly accessible. Replacing an approved photo keeps the post out of the gallery until the replacement is approved.
* **A follow or an accepted friendship puts someone in the feed.** Being both must not duplicate their posts. A pending request adds nothing. A stranger's Public post can be opened by direct link and may appear on their profile, but it stays out of the personal feed.
* **Profile and post access are separate checks.** A follower who can open Bob's Followers profile still does not see his Friends posts in the list.

For example, Alice follows Bob and Bob goes Private. His Followers posts stay in her feed, but his profile post list is closed to her. If she unfollows and they are not friends, those posts leave her feed on the next load. His approved Public photos remain in the gallery throughout.

## 3. API contract

| Method and path | Access | Success |
|---|---|---|
| `GET /api/gallery?cursor={cursor}` | Everyone | `200`, page of Public posts with approved photos |
| `GET /api/feed?cursor={cursor}` | Member | `200`, page of posts |
| `GET /api/profiles/{handle}/posts?cursor={cursor}` | §2, including guests | `200`, page of posts |

```ts
interface PostPage {
  items: Post[]              // the response from 04-posts §5
  nextCursor: string | null  // null on the last page
}
```

Send `Cache-Control: no-store` on all three. Return an empty `items` array for an empty list. Never return a total or hint that hidden posts exist.

**Author avatar.** The card needs an avatar, but the post response has no URL for it. Add a nullable `avatarUrl` to the post `author`, and show the avatar on post details too. Use a separate DTO for this. `SocialUser` stays unchanged for the lists in Settings.

**Cursor.** Omit it for the first page. Encode the last returned post's `CreatedAt.UtcTicks` and `Id` as the UTF-8 string `<utcTicks>:<id>` using invariant decimal digits, then Base64url without padding. Reject invalid encoding, extra fields, out-of-range timestamps and non-positive or out-of-range IDs. The client passes the cursor back unchanged. It grants no access and still works if the last post was deleted.

| Status | Meaning |
|---|---|
| `400` | Malformed cursor, reported under `cursor` |
| `401` | Guest requests the feed |
| `404` | Profile list for an unknown handle, a restricted profile or a block in either direction. Use one response for all three. |

## 4. Queries and paging

Add `FeedEndpoints.cs` with the three routes, mapped before the API catch-all. Share the existing post response mapping with `PostEndpoints` so that `version` and `imageReviewStatus` stay owner-only. No migration is needed.

* **Gallery.** Start with `VisiblePosts(null).Where(p => p.ImageKey != null)`. The guest query already requires approval for Public photos. Exclude `BlockedInEitherDirection(viewerId)` for signed-in viewers. Use the actual viewer ID when mapping ownership and owner-only fields. Only the visibility filter uses the guest view.
* **Feed.** Filter `VisiblePosts(viewerId)` to authors the viewer follows or has an accepted friendship with. Move the followed and friend ID queries out of `VisiblePosts` into `SocialQueries` and use them in both places. Use `Contains` to avoid duplicates.
* **Profile.** Resolve the profile and check full access with the same rules as `GET /api/profiles/{handle}`, then filter `VisiblePosts(viewerId)` by author.

Continue after the cursor with a row comparison, which Npgsql translates to `(created_at, id) < (@at, @id)`.

```csharp
query.Where(p => EF.Functions.LessThan(
    ValueTuple.Create(p.CreatedAt, p.Id), ValueTuple.Create(at, id)))
```

Apply all list and visibility filters in PostgreSQL before ordering by `CreatedAt DESC, Id DESC` and taking 11 rows. Return at most 10. Only when an eleventh row exists, build the cursor from the tenth post as read from the database. PostgreSQL stores microseconds while .NET keeps finer precision, so a timestamp from memory could skip or repeat a post.

`CreatedAt` never changes, so an edited post keeps its place. Posts published while someone scrolls appear on the next fresh load.

## 5. Vue behavior

### Routes and navigation

| Route | View | Access | Heading |
|---|---|---|---|
| `/` | Approved Public photos | Everyone | Gallery |
| `/feed` | Personal feed | `requiresAuth` | Your feed |
| `/u/:handle` | Post list below the existing profile | Full profile access required for the list | Posts (`<h2>`) |

* Rename the **Home** link to **Gallery** and add **Feed** for members.
* Send members to `/feed` after login or registration, and when they open a `guestOnly` route. A valid `redirect` still wins. Members can open the gallery at `/` as usual.
* Remove the health request from the frontend. Keep `/api/health` for hosting checks.
* On a viewer or profile handle change, clear the previous cards and cursor immediately. Cancel pending requests and ignore late responses. Watch the handle because Vue can reuse the same profile view between visits to different people.
* Selecting the current **Gallery**, **Feed** or own-profile navigation link explicitly refreshes the list from the top, even when Vue Router keeps the current route mounted.

### Post card

* Lay the gallery out as a CSS grid with one column on phones and up to three on wider screens. Fill it row by row so that visual order matches keyboard order. All photos use the same box, which keeps the rows even.
* Use an `<article>` with a heading that links to the post. Use `<h2>` in the gallery and feed, and `<h3>` on profiles.
* Gallery captions use species with optional weight first, then the story, then the photo description. Limit story and description excerpts to 60 characters and append an ellipsis if truncated. Keep the full description as alt text when provided. Fall back to “Photo” if all three are missing. Show the avatar, linked handle, publication time and [read-only counts](05-interactions.md). Open the post to interact.
* Feed and profile cards start with the byline. Keep a visually hidden heading such as “Pike by Alice” for the card link. Show the avatar, author link, relative publication time, edited indicator and any story, photo, trip date, location and catch details.
* On feed and profile cards, show the story above the photo when present, as on individual posts. Omit the story element on photo-only posts. Clamp long stories to about six lines with CSS. When the story is truncated, show a visible **Read more** cue below the excerpt that opens the full post through the existing post link.
* Use lazy loading and the same alt text as [post details](04-posts.md). Feed and profile photos span the full card width at their natural aspect ratio. Reserve a 4:3 space until the dimensions are known and reuse them when returning to the list. Gallery previews fill an 8:5 frame for ordinary landscape photos and fit other shapes without cropping. If a photo fails, show its alt text.
* Stretch the heading link across the card, including trip details and empty space. The avatar and author name or handle open the profile. Keep the like, liker list and discussion controls independent. Clicking the timestamp opens the post and hovering it shows the exact date.
* On their own posts, owners also see the audience, “Awaiting review” or “Photo rejected”. Editing and deleting stay on the post page.

### Loading and empty states

* Start loading the next page shortly before the end of the list comes into view. Allow one request at a time and cancel it when leaving the page.
* Keep **Load more** as a real button after the last card while there is a next page. Announce “10 more posts loaded.” with the actual number via `role="status"`.
* Keep focus in place during automatic loading. After a manual load, or if the focused button disappears, focus the first new post's heading link. If there are no new posts and the focused button disappears, announce the end of the list and focus the end message.
* If the first page fails, show an alert with **Try again**. If a later page fails, keep the loaded posts, stop automatic loading and offer **Try again** in place of **Load more**.
* On a profile, show posts only once full profile access is confirmed. Reload them after a relationship change. If the list returns `404`, clear the cards and refresh the profile once. If the list still fails, offer a manual retry.

| Empty list | Message and next step |
|---|---|
| Gallery | “No public photos yet” with a note about review. Link to **New post** or **Sign up**. |
| Feed | “Your feed is empty” with a suggestion to follow anglers or add friends. Link **Browse the gallery** to `/` and **View your posts** to the member's profile. |
| Own profile | “You haven’t posted yet.” Link to **New post**. |
| Someone else's profile | “No posts to show.” |

### Back navigation

On ordinary Back navigation, restore the loaded posts and reading position when the history entry is still cached. Opening a list through a link always loads it fresh.

1. Keep the five most recently visited list entries in Pinia, in memory only. Each entry holds the list path, posts, next cursor, scroll position and the ID of the post opened, if any. When adding a sixth entry, discard the least recently visited one.
2. Assign each fresh list a unique ID while its history entry is current, using `history.replaceState({ ...history.state, listId }, "")`. On Back, restore the matching entry only if its path matches and the viewer still has access to the list. Check this on profile handle changes as well as on mount. Fall back to a fresh first page at the top if the entry is missing.
3. After the cards render, restore the scroll position and focus the opened post's link with `preventScroll: true`. Use the same focus option on the page heading if the link is absent. Skip the usual heading focus in `router.afterEach` for a restored list.

Clear all stored lists when the signed-in user changes, and after any successful relationship change, post save or deletion, profile save or avatar change. Going back after one of these loads fresh data from the top. Clearing everything is simpler and safer than working out which lists were affected.

Likes and comments are the exception. They keep the stored lists and update the affected post in place. See [05-interactions §5](05-interactions.md#5-vue-behavior).

**Stale cards.** A cached card can remain visible until the next request. If `GET /api/posts/{id}` returns `404`, show the usual unavailable view and remove that ID from the cached lists. Keep their cursors and remaining cards. If a like or comment request removes a card from the list on screen, move focus only if that card contained it, as described in [05-interactions §5](05-interactions.md#5-vue-behavior). A missing image alone does not imply a missing post. No polling or extra requests on Back are needed to check individual cards.

## 6. Changes to earlier specs

Update these together with the implementation.

* **[Project plan](project-plan.md).** Describe the gallery as approved Public photos throughout. Add `GET /api/profiles/{handle}/posts` in §5.
* **[02-profiles](02-profiles.md) and [03-social](03-social.md).** Limit the gallery examples to approved Public photos.
* **[04-posts](04-posts.md).** Clarify the photo requirement for gallery inclusion in §2 and add `avatarUrl` to the post response's `author` in §5.
* **[01-auth](01-auth.md).** Change the default destination after login and registration from `/` to `/feed`, including in the manual check for unsafe redirects.

## 7. Implementation order and verification

### A. Web — `feat(feeds): add gallery, feed and profile post endpoints`

Test against PostgreSQL with separate clients. `PostEndpointsTests` checks the shared visibility query for every audience, so the feed tests cover only what each list adds. The test database keeps posts from earlier runs. Compare a new member's feed and profile in full. In the gallery, look for the test's own posts, which are the newest.

1. Verify that the gallery shows only approved Public photos to a guest, the author and a friend. Cover text-only, pending, rejected and moderated posts, approved photos on Private profiles and both block directions. Verify that removing or replacing an approved photo takes the post out of the gallery.
2. In the feed, cover a followed author, a friend, someone who is both, a pending request, a stranger's Public post and the viewer's own post. Unfollow, unfriend and block between requests and verify that the posts disappear.
3. Follow a member who then goes Private. Verify that Followers posts remain in the feed while the profile list returns `404`.
4. On profiles, verify that the owner sees Private, pending and rejected posts, a follower does not see Friends posts, and unknown, restricted and blocked profiles give the same `404`. Check a Public text-only post by direct link, in a follower's feed and on an accessible profile. It must be absent from the gallery for everyone.
5. Page through more than 20 posts, several with the same `CreatedAt` across a page boundary. Publish one post and delete the cursor post between pages. Verify that nothing else is repeated or skipped and that the last page has a null cursor. Mix text-only posts among approved photos to check that the gallery filters before taking a page.
6. Request the second page after losing access and verify that the old cursor reveals nothing. Check a few malformed cursors on the gallery, guest access to the feed, `no-store`, `avatarUrl` and that `version` and `imageReviewStatus` appear only on the viewer's own posts.

### B. Vue — `feat(feeds): add the gallery, personal feed and profile posts`

Add the API wrappers, card, shared list, routes and navigation. Walk through with a guest and two members, using only the keyboard.

1. Browse the gallery as a guest. Only approved Public photos appear. Check that a photo without species or a story uses the description for its caption and keeps the full alt text. With no description either, expect “Photo” and an alt label identifying the author. Open a post and follow the author link. Log in and verify that `/feed` opens.
2. Register a new member and check both empty-feed links. Follow someone from the gallery and verify that their visible photos and text-only posts appear in the feed.
3. Load several pages by scrolling and by button. Check announcements and focus. Stop the API, verify the retry state, then start it again and continue.
4. Follow, unfollow and block from a profile and verify that its post list changes with access. Log out on the gallery, the feed and a profile, and verify that no member-only posts remain.
5. Check **Read more** on truncated text, missing photos, portrait photos and the gallery grid from one column to three. Switch profiles during a slow request and verify that the old profile's cards never appear on the new one.

### C. Vue — `feat(feeds): restore lists on Back navigation`

1. Load three pages, open a post and go back. Verify the position, focus and that no new list request is sent. Repeat from the feed and a profile, and after leaving through the navigation instead of a post.
2. Open the same list through its link and verify that it starts fresh from the top, including when already on that route. Visit six distinct lists and verify that returning to the evicted first entry loads it fresh.
3. Edit a post, delete a post and block someone, then go back. Verify that the list reloads. Log in as another member and verify that nothing from the previous account returns.
4. Have another member make a visible post Private. Open its cached card, get the unavailable view and go back. The card should be gone, the other cards should remain and paging should still work.

Run `dotnet test TightLines.slnx` from `backend/` and `npm run lint` and `npm run build` from `frontend/`. Keep commits independently green and ask for approval before each commit.

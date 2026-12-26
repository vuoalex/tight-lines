# Feature Spec: Follows, Friendships & Blocking

Sprint 2 · [Project plan](project-plan.md) · [Profiles and visibility](02-profiles.md)

## 1. Scope

Members can follow anglers, manage friendships, and block or unblock users. The profile page uses real relationships to decide what to show. Settings lets members respond to requests and manage their own blocks, even when they cannot open the other profile.

This slice includes the Core rules, one PostgreSQL migration, API endpoints, Vue controls, and automated tests. Avatars, posts, interactions, and feeds come later. Section 6 records the decisions those features depend on.

**MVP boundary.** Following is immediate. Defer follow requests, follower directories, and removing individual followers without blocking. No notifications or user search are needed for this slice.

## 2. Relationship rules

All actions are between two distinct accounts. The signed-in member is the actor. A block in **either** direction takes precedence over follows, friendships, and profile visibility.

### Following

A follow is directional. Alice and Bob can follow each other independently. A friendship never creates a follow, and unfollowing never ends a friendship.

| Target profile | Can start following? | Can send a friend request? | Who sees the full profile besides the owner? |
|---|---|---|---|
| Public | Yes | Yes | Everyone, including guests |
| Followers | Yes | Yes | Followers and accepted friends |
| Friends | Yes | Yes | Accepted friends |
| Private | No | Yes | Nobody |

The action columns assume an authenticated non-owner, no block, and no existing relationship of the relevant type. An existing follower can always unfollow.

**Going private retains all existing followers.** Changing profile visibility leaves follows in both directions, pending requests, and friendships untouched. When a profile leaves Private, new follows are allowed again.

For example, Alice follows Bob. Bob goes Private. Alice can still see Bob's Followers posts in her feed, but cannot see his bio or the post list on his profile. If she unfollows, she cannot follow him again while his profile is Private. If they are friends, she still qualifies for Followers posts through the friendship. An approved Public photo remains eligible for the gallery regardless of profile visibility.

### Friendships

Keep the existing `FriendshipStatus` values `Pending` and `Accepted` in storage. Derive a viewer-relative `FriendshipState` for the rules and API. Alice sees her request as outgoing while Bob sees the same row as incoming.

| Actor's current state | Action | Result | Persistence |
|---|---|---|---|
| `None` | Request | `OutgoingPending` | Insert a pending row with the actor as requester |
| `OutgoingPending` | Request again | `OutgoingPending` | No change |
| `IncomingPending` | Request or accept | `Friends` | Accept the original row and set `RespondedAt` |
| `OutgoingPending` | Cancel | `None` | Delete the pending row |
| `IncomingPending` | Decline | `None` | Delete the pending row |
| `Friends` | Request or accept again | `Friends` | No change |
| `Friends` | Unfriend | `None` | Delete the accepted row |

Only the recipient can accept a pending request. A pending request never grants friend access. Either person can request again after cancellation, decline, or unfriending. Removing a friendship leaves any independent follows intact.

Check the current state before acting on an older view. For example, if Bob accepts while Alice still sees **Cancel request**, her cancellation must leave the friendship intact. Reject invalid transitions with `409` and reload the current state.

### Blocking

Each member owns their own block. The effect applies to both people as soon as either block exists.

1. Insert the actor's block, remove both directions of follow, and remove any pending or accepted friendship in one transaction.
2. While either block exists, both profile lookups return the same `404` as an unknown handle. Neither person can follow, request, or accept. The other person can still create an independent block by handle in Settings.
3. Unblock removes only the actor's block. It never restores follows, pending requests, or friendships. If the opposite block remains, both profiles still return `404`.

Example: Alice blocks Bob, Bob blocks Alice, then Alice unblocks Bob. Alice's block list is empty. Bob's still contains Alice. Neither can open the other's profile until Bob also unblocks.

Blocks apply to signed-in identities. Public content remains accessible to guests. Never disclose who has blocked the viewer.

## 3. Core and persistence

### Pure rules in `TightLines.Core/Social/`

Write xUnit theories first. Test the friendship table in both directions, including invalid actions. Keep the decision about whether a new follow is allowed separate from whether an existing follower can view content.

* `FriendshipRules` decides the transition from the actor's state and intended action. Web maps that decision to a write, no change, or conflict.
* Use the same follow eligibility rule for the profile's **Follow** button and the follow endpoint. Recheck eligibility on the server when writing.
* Keep `VisibilityRules.CanView` and `ViewerRelation` as the shared audience rules. Only an accepted friendship sets `IsFriend`. Only a follow **from the viewer to the owner** sets `IsFollower`. Either block sets `IsBlocked`.

Keep database access, transactions, DTOs, and HTTP results in Web.

### PostgreSQL and EF Core

Add the following entities to `AppDbContext` in one `AddSocialRelationships` migration. Both user IDs on every row are required integer foreign keys to `users.id`. Use the existing snake_case and string enum conventions. Record timestamps in UTC.

| Table | Composite primary key | Other fields |
|---|---|---|
| `follows` | `(follower_id, followee_id)` | `created_at` |
| `friendships` | `(requester_id, addressee_id)` | `status`, `created_at`, nullable `responded_at` |
| `blocks` | `(blocker_id, blocked_id)` | `created_at` |

* Add a check constraint to each table rejecting equal user IDs. The ordered keys allow reciprocal follows and blocks while preventing duplicates.
* Enforce one friendship per **unordered** pair with a unique index on `LEAST(requester_id, addressee_id)` and `GREATEST(requester_id, addressee_id)`. Preserve the original requester when accepting. Index the recipient side for incoming request lookups.
* Use EF Core transactions for changes that must succeed or fail together, including blocking and relationship cleanup. Handle duplicate or conflicting writes without unhandled errors. Choose the concurrency strategy during implementation.
* Simultaneous reciprocal requests must finish with one accepted row. A block racing a follow or request must leave no follow or friendship. A follow racing a switch to Private succeeds only if it takes effect before the switch.

## 4. API contract

### Profiles

Extend `ProfileEndpoints.ResolveViewerAsync` beyond the Sprint 1 owner/guest placeholder. Resolve both directions of friendship and blocking, plus the viewer's outgoing follow. Pass the resulting relation to the existing visibility rules. Return `404` for a block before building any profile response.

Add a nullable `relationship` to `ProfileResponse`. It is null for guests and the owner, including `PUT /api/profiles/me`. Other signed-in viewers receive the following fields even on a restricted profile.

```ts
type FriendshipState = 'None' | 'IncomingPending' | 'OutgoingPending' | 'Friends'

interface Relationship {
  isFollowing: boolean
  canFollow: boolean
  friendshipState: FriendshipState
}
```

`canFollow` means a **new** follow is possible now. A retained follower of a private profile gets `isFollowing: true` and `canFollow: false`, so the UI offers **Unfollow**. Keep `profileVisibility` owner-only. Restricted responses still return null for `bio`, `createdAt`, and `profileVisibility`. No block flag is returned on a profile.

### Social endpoints

Map these routes before the API catch-all. All require authentication. Read the actor ID from the principal. Each `{userId}` identifies the **other** member. Every successful write returns `204 No Content`. Reads return `200 OK`.

| Method and path | Behavior |
|---|---|
| `POST /api/follows/{userId}` | Follow immediately. Repeating an existing follow succeeds even if the target has since gone Private. A new follow against Private returns `409`. |
| `DELETE /api/follows/{userId}` | Remove the actor's outgoing follow only. Already absent is a success. |
| `POST /api/friends/{userId}` | Send a request or accept an incoming request according to §2. |
| `PUT /api/friends/{userId}` | Accept an incoming request. Missing or outgoing request returns `409`. |
| `DELETE /api/friends/{userId}?action=cancel` | Require an explicit action of `cancel`, `decline`, or `unfriend`. Check the current state against §2 before deleting. |
| `GET /api/friends/requests` | List the actor's incoming and outgoing pending requests. |
| `POST /api/blocks/{userId}` | Block from a profile. Repeating the block succeeds. |
| `POST /api/blocks` | Block from Settings using JSON `{ "handle": "alice" }`. Resolve the handle directly, even if the profile would return `404`. Use the same block operation as the ID route. |
| `DELETE /api/blocks/{userId}` | Remove only the actor's block. Already absent is a success. |
| `GET /api/blocks` | List only the accounts the actor has blocked. |

For the handle form, trim whitespace, allow one leading `@`, validate the remaining handle using the registration rules, and look it up case-insensitively. A successful block gives the same response whether or not a reverse block exists. The blocked list shows only enough information to identify and unblock the account.

**List responses.** Sort newest first, breaking ties by user ID. Return empty arrays for empty lists. Exclude accepted friendships and blocked pairs from requests.

```ts
interface SocialUser {
  id: number
  handle: string
  displayName: string
}

interface FriendRequests {
  incoming: SocialUser[]
  outgoing: SocialUser[]
}

// GET /api/blocks returns SocialUser[]
```

**Errors.** Use the existing ProblemDetails and validation conventions. Return `401` for guests, `400` for self-actions or invalid input, `404` for an unknown target or a blocked follow/friend action, and `409` for a valid action that conflicts with the current state. Block and unblock operations must remain available when a reverse block exists. Never return the direction of a block in an error.

## 5. Vue behavior

Add typed wrappers in `frontend/src/api/social.ts` through `apiFetch`. Update `api/profiles.ts` to mirror the new response. Keep social controls in small components so that request and block forms do not interfere with the profile form.

### Profile — `/u/:handle`

* Guests see no social controls. Owners keep **Edit profile**. Other signed-in members see the relevant actions on full and restricted profiles.
* Show **Unfollow** if already following, otherwise **Follow** when allowed. Show **Block** independently. Use “This profile is restricted.” for inaccessible details. A restricted profile may still allow following.
* Show **Add friend**, **Cancel request**, **Accept** and **Decline**, or **Unfriend** according to the four friendship states. Confirm blocking and unfriending. Explain that blocking removes follows and friendships and unblocking does not bring them back.
* Refresh the profile after a relationship change. Following or accepting may reveal the bio immediately. Unfollowing or unfriending may hide it. After blocking, clear the profile and take the actor to their blocked list in Settings.
* Reload when either the handle or the signed-in user changes. Clear previous viewer data immediately and ignore late responses from older requests. Logging out on a private profile must remove the bio and owner controls without a manual refresh.

### Settings — `/settings`

* Keep the audience descriptions short. When **Followers** is selected, explain that anyone can follow without approval. When **Private** is selected, explain that existing followers stay, new people cannot follow and posts keep their own visibility. Mention the [temporary audience for pending and rejected Public photos](04-posts.md#2-who-can-see-a-post).
* **Friend requests** has separate incoming and outgoing lists. Link to profiles. Offer **Accept** and **Decline** on incoming rows and **Cancel request** on outgoing rows.
* **Blocked users** includes a labeled **Handle (required)** field, **Block** button, and a list with **Unblock** actions. Show handles as text because blocked profiles return `404`. After unblocking, refresh the list without assuming the profile is accessible.
* Each section has independent loading, empty, and error states. Preserve unsaved profile edits while managing relationships.

### Keyboard and feedback

Use real buttons with visible focus and include the handle in accessible names for repeated actions. Disable duplicate submissions while a write is pending. Announce success via `role="status"` and errors via `role="alert"`. If a row disappears, move focus to the next available action or the section heading. On conflict, refresh the affected state and explain what changed.

## 6. Rules for later Sprint 2 features

Apply these rules when implementing posts and feeds. No post queries or image endpoints are part of this migration.

* Check post visibility independently from profile visibility. A profile post list requires access to the profile **and** to each listed post. Enforce blocks when serving posts and images, including direct URLs.
* On Charlie's post, if Alice and Bob have a block in either direction, Bob cannot see Alice's comments. Exclude them from Bob's comment count. Keep the comments stored so they can reappear when both blocks are gone.
* If Alice and Charlie, the post owner, have a block in either direction, hide Alice's comments on his posts from everyone, including guests, and from every count. This applies to comments only. See [05-interactions §2](05-interactions.md#2-who-can-see-what).
* Alice's like still counts. Hide her identity from Bob, including her ID, handle, display name, and avatar. For other likers, show identities only when their full profile is visible to the viewer. Private profiles always contribute anonymously to others. Keep the viewer's own `likedByMe` available.
* Cards and post details show only the number of likes. The liker dialog names the first two visible people. For example, six likes with two visible identities read “David, Emma and 4 others liked this post.” With no visible identities, show “6 people liked this post.”
* “Others” counts everyone outside the two names. Show the anonymous count separately and include only identities hidden from the viewer. The two-name preview and paging must not change it.
* Refresh affected feed data on relationship changes. Clear viewer-specific data on logout or account changes. Preserve loaded posts and reading position on ordinary Back navigation in the infinite-scrolling feeds.

## 7. Verification and implementation order

### A. Core — `feat(core): add follow and friendship rules`

Use TDD for every transition in §2, including crossed requests, duplicate actions, invalid direction, block precedence, and Private follow eligibility. Keep the existing visibility matrix green.

### B. Web — `feat(social): add relationships and enforce profile access`

Add the migration, profile response extension, and endpoints. Use the shared `TightLinesWebFactory` and separate authenticated clients against PostgreSQL. Verify the following with fresh reads after writes.

1. Guests receive `401` on all social routes. Check invalid handles, unknown users, self-actions, and invalid or missing delete actions.
2. Reciprocal follows coexist. Duplicates leave one row. Only the correct direction unlocks a Followers profile. Follow → Private → unfollow → retry proves retention and rejection of new follows.
3. Pending requests grant no access. Verify direction in both users' lists. Test cancel, decline, accept, unfriend, reciprocal auto-accept, and a stale cancellation after acceptance. A friend sees Friends and Followers profiles but cannot open a Private profile in full.
4. Block from each direction with reciprocal follows and either a pending or accepted friendship. Check cleanup, blocked writes, two profile `404` responses, and absence from requests. Block back by handle, unblock one side, then both. Verify that no relationship returns.
5. Test uniqueness and self-relationship constraints directly. With separate database contexts, coordinate a block with a concurrent follow or friend request. Verify the response codes and confirm that only the block remains. Keep sequential reciprocal auto-acceptance in the MVP tests (§7 B.3) and defer the simultaneous reciprocal-request test until after the MVP.
6. Confirm the profile and settings lists expose only the allowed fields. Test that an unrelated third account keeps its original access throughout.

### C. Vue — `feat(social): add profile actions and relationship settings`

Walk through the following with two accounts in separate browser sessions, using only the keyboard.

1. Follow a restricted Followers profile and verify the bio appears. Switch it to Private and verify the retained **Unfollow** action. Unfollow and confirm **Follow** is unavailable.
2. Send a request, accept in Settings, then unfriend. Check the controls and accessible details on both profiles after refresh.
3. Block from a profile, block back by handle, then unblock one side at a time. Verify focus, announcements, and empty lists.
4. Log out while viewing a private bio, including while a profile request is in flight. Confirm the guest view never regains owner information.

Run `dotnet test TightLines.slnx` from `backend/` and `npm run lint` and `npm run build` from `frontend/`. Keep each implementation commit independently green and ask for approval before committing.

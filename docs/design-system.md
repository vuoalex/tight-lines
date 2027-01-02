# Tight Lines design system

[Project plan](project-plan.md) · [Profiles](02-profiles.md) · [Interactions](05-interactions.md) · [Feeds](06-feeds.md)

This guide describes the first iteration of the frontend redesign. Review the palette, typography, illustration and dimensions with real fishing photos and adjust them as needed.

**Let the photos lead.** Give the public gallery a sense of place with a quiet landscape and a spacious grid. Keep the personal feed compact so members can read stories, follow discussions and log a trip with little scrolling.

## Brand and color

Use the SVGs in [frontend/src/assets/branding](../frontend/src/assets/branding/). Keep their original proportions. The transparent wordmark replaces the TL mark at `48rem` (768px with default settings). Only the square favicon has a white background.

Define shared variables in [base.css](../frontend/src/assets/base.css). Keep layout rules close to the Vue components that use them.

| CSS variable | Value | Use |
|---|---|---|
| `--color-accent` | `#004F48` | Brand teal, headings, links, primary buttons and focus rings |
| `--color-accent-hover` | `#003D38` | Hovered primary buttons and links |
| `--color-sage` | `#E8EFEB` | Gallery header and quiet backgrounds |
| `--color-page` | `#F7F9F8` | Page background |
| `--color-surface` | `#FFFFFF` | Navigation, cards, menus and forms |
| `--color-text` | `#1C2928` | Body text |
| `--color-muted` | `#526562` | Timestamps, handles and supporting text |
| `--color-divider` | `#DCE5E1` | Decorative separators |
| `--color-border` | `#6D817B` | Input outlines and essential control boundaries |
| `--color-highlight` | `#D95716` | Active navigation underline |
| `--color-error` | `#B42318` | Errors and destructive actions |

White text on brand teal has a contrast ratio of 9.49:1. Orange on white reaches 3.94:1, so keep navigation labels dark and pair the orange underline with a bolder label and `aria-current="page"`. The pale divider is too light to identify a form field on its own.

## Type and layout

* Use locally bundled **Manrope** for headings and body text with `system-ui, sans-serif` as fallbacks. Reserve script lettering for the logo.
* Start with page titles at `2rem` to `3rem`, card headings at `1.125rem`, body text at `1rem` with 1.5 line height and metadata at `0.875rem`. Allow long names, translated browser text and zoomed content to wrap.
* Use a 4px spacing scale with 16px page gutters on phones and 24px on larger screens. Leave 20px between posts. Round the outer corners of full posts and gallery thumbnails with `--radius`.
* Give action buttons fully rounded ends and keep the full rectangular hit area. Reserve shadows for floating elements such as the account dropdown.
* Center the content. Start with a gallery width of `72rem`, a feed width of `42rem` and a form width of `28rem`. Align the gallery heading with the first column.

## Navigation

The logo is a link named **Tight Lines home**. It opens the public gallery (`/`) for guests and the personal feed (`/feed`) for members, including admins. Keep `/` available to everyone. Preserve explicit return destinations after login.

| Layout | Start | Center | End |
|---|---|---|---|
| Desktop, guest | Wordmark | Gallery | Log in · Sign up |
| Desktop, member | Wordmark | Gallery · Feed | **+ New post** · Account avatar |
| Mobile, guest | TL mark | | Log in · Sign up |
| Mobile, member | TL mark | | Account avatar |

Use a white sticky header with a subtle lower divider. On mobile, give members a bottom bar with **Gallery**, **New post** and **Feed**. Keep the center action easy to reach. Allow for device safe areas and reserve space so neither bar obscures content, focus outlines or **Load more**.

Use `lucide-vue-next` throughout. Pair `Images` with Gallery, `House` with Feed and `Plus` with New post. Use labels beside desktop icons and below mobile icons when space permits. Hide decorative icons from assistive technology. Give every icon-only control an accessible name and aim for a 44px touch target.

### Account dropdown

Use the member's photo in a circular button, with the existing [UserAvatar](../frontend/src/components/UserAvatar.vue) fallback (`CircleUserRound`). Give the button an accessible name such as “Account for @linnea”, `aria-expanded` and `aria-controls`. Keep the avatar itself decorative.

* Start with **My profile**, followed by **Settings**, **Moderation** for admins only, and **Log out**. Keep friend requests and blocked users in Settings.
* Support click, tap, Enter and Space. Allow hover on devices with a precise pointer. Keep the dropdown open while the pointer moves into it or keyboard focus stays inside.
* Use ordinary links and a real logout button in tab order. Escape closes the dropdown and returns focus to the trigger. Close on outside click, when focus leaves the dropdown and trigger, or after navigation.
* Wait for the session check before showing account actions. Refresh the avatar when it changes and clear it on logout.

## Gallery and feed

| | Public gallery | Personal feed |
|---|---|---|
| Purpose | Discover approved public photos | Catch up with friends and followed anglers |
| Header | Gallery heading, short introduction and optional lake illustration | Compact “Your feed” heading |
| Layout | One, two or three columns as space allows, in reading order | One column, including text-only posts |
| Card | Photo, short heading, avatar, handle, time and read-only counts | Byline, story and/or photo, optional trip details, like and discussion controls |

**Gallery header.** Use a shallow sage band, roughly 140–180px tall on desktop. A decorative fishing landscape fades in from the right. Keep the heading on a solid background. The illustration lives in a CSS pseudo-element so it can be removed independently of the heading.

**Photos.** On the feed, profiles and individual posts, show the story above the photo when both are present. Omit the story on photo-only posts. The photo spans the card edge to edge at its original aspect ratio. Keep the byline, story and controls inset. Gallery previews use an 8:5 frame. Landscape photos with width-to-height ratios from 4:3 through 1.9 fill the gallery frame with a small center crop. Fit portraits, squares and panoramas inside the gallery frame. Reserve space before loading and show the alt text if the image fails. Use the optional description or fall back to the author, species and location when available.

**Captions.** Lead with species and weight when available, for example “Northern pike · 6.4 kg”. A species alone works too. Without a species, use a short excerpt from the story or, for photo-only posts, the photo description. Use “Photo” only if neither is available. Put the linked author and publication time below.

**Card links.** The whole card opens the post, including the timestamp, trip details and padding. Keep interaction controls independent. The avatar, display name and handle open the author's profile on cards, post details and comments.

**Bylines.** Start full posts with the author and relative publication time. Keep the post heading available to screen readers. Show relative times on gallery cards and comments too, with the exact timestamp available on hover. Keep the trip date absolute.

**Counts.** Pair `Heart` and `MessageCircle` with numbers. Include labels such as “24 likes” and “3 comments” for screen readers. Gallery counts are read-only. On full posts use two equal-sized controls with a 1rem gap above them and no divider. The heart toggles a like, a nonzero like count opens the list of people, and the comment control opens the discussion.

**Scope.** Keep chronological ordering. Leave Latest, Popular and Filters out until there is a working choice to offer. Length in centimeters is a future data field. The current editor supports species and weight in kilograms.

## Other screens

* **Profiles** lead with avatar, name, handle, optional bio and available social actions. Omit empty bios. Keep the member's fishing log below, with the same full cards as the feed.
* **Post details** give the photo, story and discussion room. Keep audience and review labels visible to the owner.
* **Forms** use explicit labels, visible “required” text and errors linked to their fields. Use a filled teal primary button, a quieter secondary action and clear wording for destructive actions.
* **Settings, post editor and moderation** use compact headings. Show status and errors in text, including pending and rejected photos. Preserve the existing permission checks.

## Implementation and review

Keep the visibility rules, paging, focus management and Back navigation from the feature specs. The [session response](../frontend/src/api/auth.ts) omits the avatar URL. The auth store loads the member's profile in the background and uses the existing avatar fallback while waiting.

Before accepting a screen, check it with a keyboard and touch, at narrow widths and 200% zoom, and with guest, member and admin accounts where relevant. Check focus after navigation and Escape, contrast on every background, long handles, missing avatars, empty lists, failed images and retry states. Verify that returning from a post restores the correct card and scroll position.

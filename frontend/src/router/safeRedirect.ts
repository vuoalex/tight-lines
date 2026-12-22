/**
 * Returns `raw` as an in-app path only if it resolves to this origin; otherwise `fallback`.
 * Rejects `//evil.com`, `/\evil.com`, `https://evil.com` and `javascript:` (open-redirect guard).
 */
export function safeRedirect(raw: unknown, fallback = "/feed"): string {
  if (typeof raw !== "string" || raw === "") return fallback;

  try {
    const url = new URL(raw, window.location.origin);
    if (url.origin !== window.location.origin) return fallback;
    return url.pathname + url.search + url.hash;
  } catch {
    return fallback;
  }
}

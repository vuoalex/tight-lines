import { apiFetch } from "./client";
import type { Post } from "./posts";

export type PostListPath = "/api/gallery" | "/api/feed" | `/api/profiles/${string}/posts`;

export interface PostPage {
  items: Post[];
  /** Pass it back unchanged for the next page. Null on the last page. */
  nextCursor: string | null;
}

export function getPostPage(list: PostListPath, cursor: string | null, signal: AbortSignal) {
  const query = cursor ? `?cursor=${encodeURIComponent(cursor)}` : "";
  return apiFetch<PostPage>(`${list}${query}`, { signal });
}

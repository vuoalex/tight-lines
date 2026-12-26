import { shallowReactive, watch } from "vue";
import { defineStore } from "pinia";
import { ApiError } from "@/api/client";
import { likePost, unlikePost, type InteractionSummary } from "@/api/interactions";
import type { Post } from "@/api/posts";
import { useAuthStore } from "./auth";
import { usePostListsStore } from "./postLists";

/**
 * Holds the latest like state and counts for each post. Cards and post details show these values,
 * so the list on screen, the saved lists and the open post always agree.
 */
export const useInteractionsStore = defineStore("interactions", () => {
  const auth = useAuthStore();
  const lists = usePostListsStore();
  const summaries = shallowReactive(new Map<number, InteractionSummary>());
  /** Posts with a write in progress. One at a time keeps the responses in order. */
  const pendingIds = shallowReactive(new Set<number>());
  /** Posts that turned out to be gone. The page showing one removes it. */
  const unavailableIds = shallowReactive(new Set<number>());
  /** Finished writes in order, so that a slower read can't bring back older values. */
  const writes: { postId: number; result: Partial<InteractionSummary> }[] = [];
  let session = new AbortController();

  const get = (post: Post): InteractionSummary => summaries.get(post.id) ?? post;

  /** Call just before requesting posts, and pass the result to `remember` with the response. */
  const startRead = () => writes.length;

  function remember(posts: Post[], readStart: number) {
    const newerWrites = writes.slice(readStart);
    for (const { id, likeCount, likedByMe, commentCount } of posts) {
      const summary = { likeCount, likedByMe, commentCount };
      for (const write of newerWrites) {
        if (write.postId === id) Object.assign(summary, write.result);
      }
      summaries.set(id, summary);
      unavailableIds.delete(id);
    }
  }

  /** Keeps going when the member leaves the page. Throws if the page should offer a retry. */
  async function setLiked(post: Post, liked: boolean) {
    if (pendingIds.has(post.id)) return;
    const { signal } = session;
    pendingIds.add(post.id);
    try {
      const result = await (liked ? likePost : unlikePost)(post.id, signal);
      if (signal.aborted) return;
      writes.push({ postId: post.id, result });
      summaries.set(post.id, { ...get(post), ...result });
    } catch (error) {
      if (signal.aborted) return;
      if (!(error instanceof ApiError && error.status === 404)) throw error;
      lists.removePost(post.id);
      unavailableIds.add(post.id);
    } finally {
      // After a change of member the set belongs to the new session.
      if (!signal.aborted) pendingIds.delete(post.id);
    }
  }

  // Run at once, so a late response can't reach the next session, even for the same member.
  watch(
    () => auth.user?.id,
    () => {
      session.abort();
      session = new AbortController();
      summaries.clear();
      pendingIds.clear();
      unavailableIds.clear();
      writes.length = 0;
    },
    { flush: "sync" },
  );

  return { pendingIds, unavailableIds, get, startRead, remember, setLiked };
});

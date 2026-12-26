import { shallowReactive, watch } from "vue";
import { defineStore } from "pinia";
import { ApiError } from "@/api/client";
import * as api from "@/api/interactions";
import type { InteractionSummary } from "@/api/interactions";
import type { Post } from "@/api/posts";
import { useAuthStore } from "./auth";
import { usePostListsStore } from "./postLists";

const isNotFound = (error: unknown) => error instanceof ApiError && error.status === 404;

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

  /** Call just before a read, and pass the result to `remember` or `rememberCount` with the response. */
  const startRead = () => writes.length;

  const newerValues = (postId: number, readStart: number): Partial<InteractionSummary> =>
    Object.assign(
      {},
      ...writes
        .slice(readStart)
        .filter((write) => write.postId === postId)
        .map((write) => write.result),
    );

  function remember(posts: Post[], readStart: number) {
    for (const { id, likeCount, likedByMe, commentCount } of posts) {
      const summary = { likeCount, likedByMe, commentCount };
      summaries.set(id, { ...summary, ...newerValues(id, readStart) });
      unavailableIds.delete(id);
    }
  }

  /** Comment and liker pages return a count as well, which can be newer than the one on the post. */
  function rememberCount(postId: number, count: Partial<InteractionSummary>, readStart: number) {
    const known = summaries.get(postId);
    if (known) summaries.set(postId, { ...known, ...count, ...newerValues(postId, readStart) });
  }

  function markUnavailable(postId: number) {
    lists.removePost(postId);
    unavailableIds.add(postId);
  }

  /**
   * Keeps going when the member leaves the page. Returns null if there is nothing left for the page
   * to do, and throws if it should offer a retry.
   */
  async function write<T>(
    post: Post,
    send: (signal: AbortSignal) => Promise<T>,
    getSummary: (response: T) => Partial<InteractionSummary>,
  ): Promise<T | null> {
    if (pendingIds.has(post.id)) return null;
    const { signal } = session;
    pendingIds.add(post.id);
    try {
      const response = await send(signal);
      if (signal.aborted) return null;
      const result = getSummary(response);
      writes.push({ postId: post.id, result });
      summaries.set(post.id, { ...get(post), ...result });
      return response;
    } catch (error) {
      if (signal.aborted) return null;
      if (!isNotFound(error)) throw error;
      markUnavailable(post.id);
      return null;
    } finally {
      // After a change of member the set belongs to the new session.
      if (!signal.aborted) pendingIds.delete(post.id);
    }
  }

  const setLiked = (post: Post, liked: boolean) =>
    write(
      post,
      (signal) => (liked ? api.likePost : api.unlikePost)(post.id, signal),
      ({ likeCount, likedByMe }) => ({ likeCount, likedByMe }),
    );

  async function addComment(post: Post, body: string) {
    const response = await write(
      post,
      (signal) => api.addComment(post.id, body, signal),
      ({ commentCount }) => ({ commentCount }),
    );
    return response?.comment ?? null;
  }

  async function deleteComment(post: Post, commentId: number) {
    let outcome: "deleted" | "missing" = "deleted";
    const response = await write(
      post,
      async (signal) => {
        try {
          return await api.deleteComment(post.id, commentId, signal);
        } catch (error) {
          if (!isNotFound(error)) throw error;
          // Perhaps only the comment is gone. This read fails with a 404 too if the post is.
          outcome = "missing";
          return api.getComments(post.id, null, signal);
        }
      },
      ({ commentCount }) => ({ commentCount }),
    );
    return response && outcome;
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

  return {
    pendingIds,
    unavailableIds,
    get,
    startRead,
    remember,
    rememberCount,
    markUnavailable,
    setLiked,
    addComment,
    deleteComment,
  };
});

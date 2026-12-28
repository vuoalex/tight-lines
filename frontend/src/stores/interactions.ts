import { shallowReactive, watch } from "vue";
import { defineStore } from "pinia";
import { ApiError } from "@/api/client";
import * as api from "@/api/interactions";
import type { InteractionSummary } from "@/api/interactions";
import type { Post } from "@/api/posts";
import { useAuthStore } from "./auth";
import { usePostListsStore } from "./postLists";

const isNotFound = (error: unknown) => error instanceof ApiError && error.status === 404;

// A slow read may predate a like, a comment, or both. Only the last write of each kind matters.
interface StoredSummary extends InteractionSummary {
  likeRevision?: number;
  commentRevision?: number;
}

/**
 * Holds the latest like state and counts for each post. Cards and post details show these values,
 * so the list on screen, the saved lists and the open post always agree.
 */
export const useInteractionsStore = defineStore("interactions", () => {
  const auth = useAuthStore();
  const lists = usePostListsStore();
  const summaries = shallowReactive(new Map<number, StoredSummary>());
  /** One write per post. A newly opened discussion or liker dialog can wait for it. */
  const pendingWrites = shallowReactive(new Map<number, Promise<unknown>>());
  /** Posts that turned out to be gone. The page showing one removes it. */
  const unavailableIds = shallowReactive(new Set<number>());
  let revision = 0;
  let session = new AbortController();

  const get = (post: Post): InteractionSummary => summaries.get(post.id) ?? post;

  /** Call just before a read, and pass the result to `remember` or `rememberCount` with the response. */
  const startRead = () => revision;

  function remember(posts: Post[], readStart: number) {
    for (const { id, likeCount, likedByMe, commentCount } of posts) {
      const summary = { likeCount, likedByMe, commentCount };
      if (summaries.has(id)) rememberCount(id, summary, readStart);
      else summaries.set(id, summary);
      unavailableIds.delete(id);
    }
  }

  /** Comment and liker pages return a count as well, which can be newer than the one on the post. */
  function rememberCount(postId: number, count: Partial<InteractionSummary>, readStart: number) {
    const current = summaries.get(postId);
    if (!current) return;
    const next = { ...current, ...count };
    if ((current.likeRevision ?? 0) > readStart) {
      next.likeCount = current.likeCount;
      next.likedByMe = current.likedByMe;
    }
    if ((current.commentRevision ?? 0) > readStart) next.commentCount = current.commentCount;
    summaries.set(postId, next);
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
    if (pendingWrites.has(post.id)) return null;
    const { signal } = session;
    try {
      const request = send(signal);
      pendingWrites.set(post.id, request);
      const response = await request;
      if (signal.aborted) return null;
      const result = getSummary(response);
      const next: StoredSummary = { ...get(post), ...result };
      if (result.likeCount !== undefined) next.likeRevision = ++revision;
      if (result.commentCount !== undefined) next.commentRevision = ++revision;
      summaries.set(post.id, next);
      return response;
    } catch (error) {
      if (signal.aborted) return null;
      if (!isNotFound(error)) throw error;
      markUnavailable(post.id);
      return null;
    } finally {
      // After a change of member the map belongs to the new session.
      if (!signal.aborted) pendingWrites.delete(post.id);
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
      pendingWrites.clear();
      unavailableIds.clear();
      revision = 0;
    },
    { flush: "sync" },
  );

  return {
    pendingWrites,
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

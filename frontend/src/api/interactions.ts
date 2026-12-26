import { apiFetch } from "./client";
import type { PostAuthor } from "./posts";

export interface InteractionSummary {
  likeCount: number;
  likedByMe: boolean;
  /** Only comments visible to this viewer. */
  commentCount: number;
}

export type LikeState = Pick<InteractionSummary, "likeCount" | "likedByMe">;

export interface LikerPage {
  /** Only people whose identity this viewer may see. */
  items: PostAuthor[];
  nextCursor: string | null;
  likeCount: number;
  /** Likes by everyone else. Names on a later page are not included. */
  anonymousCount: number;
}

export interface PostComment {
  id: number;
  author: PostAuthor;
  body: string;
  createdAt: string;
  canDelete: boolean;
}

export interface CommentPage {
  items: PostComment[];
  nextCursor: string | null;
  commentCount: number;
}

const pageQuery = (cursor: string | null) =>
  cursor ? (`?cursor=${encodeURIComponent(cursor)}` as const) : "";

export const likePost = (id: number, signal: AbortSignal) =>
  apiFetch<LikeState>(`/api/posts/${id}/like`, { method: "POST", signal }, { keepLists: true });

export const unlikePost = (id: number, signal: AbortSignal) =>
  apiFetch<LikeState>(`/api/posts/${id}/like`, { method: "DELETE", signal }, { keepLists: true });

export const getLikers = (id: number, cursor: string | null, signal: AbortSignal) =>
  apiFetch<LikerPage>(`/api/posts/${id}/likes${pageQuery(cursor)}`, { signal });

export const getComments = (id: number, cursor: string | null, signal: AbortSignal) =>
  apiFetch<CommentPage>(`/api/posts/${id}/comments${pageQuery(cursor)}`, { signal });

export const addComment = (id: number, body: string, signal: AbortSignal) =>
  apiFetch<{ comment: PostComment; commentCount: number }>(
    `/api/posts/${id}/comments`,
    { method: "POST", body: JSON.stringify({ body }), signal },
    { keepLists: true },
  );

export const deleteComment = (id: number, commentId: number, signal: AbortSignal) =>
  apiFetch<{ commentCount: number }>(
    `/api/posts/${id}/comments/${commentId}`,
    { method: "DELETE", signal },
    { keepLists: true },
  );

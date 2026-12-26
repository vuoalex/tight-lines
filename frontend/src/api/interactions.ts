import { apiFetch } from "./client";

export interface InteractionSummary {
  likeCount: number;
  likedByMe: boolean;
  /** Only comments visible to this viewer. */
  commentCount: number;
}

export type LikeState = Pick<InteractionSummary, "likeCount" | "likedByMe">;

export const likePost = (id: number, signal: AbortSignal) =>
  apiFetch<LikeState>(`/api/posts/${id}/like`, { method: "POST", signal }, { keepLists: true });

export const unlikePost = (id: number, signal: AbortSignal) =>
  apiFetch<LikeState>(`/api/posts/${id}/like`, { method: "DELETE", signal }, { keepLists: true });

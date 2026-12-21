import { apiFetch, submitForm } from "./client";
import type { VisibilityLevel } from "./profiles";
import type { SocialUser } from "./social";

interface CatchDetails {
  text: string;
  visibility: VisibilityLevel;
  species: string | null;
  weight: number | null;
  location: string | null;
  catchDate: string | null;
  imageAltText: string | null;
}

interface PostDetails extends CatchDetails {
  id: number;
  author: SocialUser;
  imageUrl: string | null;
  createdAt: string;
  updatedAt: string | null;
}

export interface OwnPost extends PostDetails {
  isOwner: true;
  version: number;
  imageReviewStatus: "NotRequired" | "Pending" | "Rejected" | "Approved";
}

export type Post = OwnPost | (PostDetails & { isOwner: false });

export const getPost = (id: number, signal: AbortSignal) =>
  apiFetch<Post>(`/api/posts/${id}`, { signal });

export interface PostDraft {
  text: string;
  visibility: VisibilityLevel | "";
  species: string;
  weight: string;
  location: string;
  catchDate: string;
  imageAltText: string;
}

export function savePost(
  draft: PostDraft,
  original: OwnPost | null,
  photo: File | null,
  removePhoto: boolean,
  signal: AbortSignal,
) {
  const body = new FormData();
  for (const [field, value] of Object.entries(draft)) body.set(field, value.trim());
  if (photo) body.set("image", photo);
  if (!original) return submitForm<OwnPost>("/api/posts", "POST", body, signal);

  body.set("version", String(original.version));
  body.set("imageAction", photo ? "Replace" : removePhoto ? "Remove" : "Keep");
  return submitForm<OwnPost>(`/api/posts/${original.id}`, "PUT", body, signal);
}

export const deletePost = (post: OwnPost, signal: AbortSignal) =>
  apiFetch<void>(`/api/posts/${post.id}?version=${post.version}`, { method: "DELETE", signal });

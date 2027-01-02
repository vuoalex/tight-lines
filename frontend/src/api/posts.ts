import { apiFetch, submitForm } from "./client";
import type { InteractionSummary } from "./interactions";
import type { Explanation } from "./moderation";
import type { VisibilityLevel } from "./profiles";
import type { SocialUser } from "./social";

export interface PostAuthor extends SocialUser {
  avatarUrl: string | null;
}

export interface PostContent {
  id: number;
  author: SocialUser;
  text: string;
  visibility: VisibilityLevel;
  eventDate: string | null;
  location: string | null;
  species: string | null;
  weight: number | null;
  imageUrl: string | null;
  imageAltText: string | null;
  createdAt: string;
  updatedAt: string | null;
}

interface PostDetails extends PostContent, InteractionSummary {
  author: PostAuthor;
}

export interface OwnPost extends PostDetails {
  isOwner: true;
  version: number;
  imageReviewStatus: "NotRequired" | "Pending" | "Rejected" | "Approved";
  imageRejection?: Explanation | null;
}

export type Post = OwnPost | (PostDetails & { isOwner: false });

export const postTitle = (post: Post) => `${post.species ?? "Post"} by ${post.author.displayName}`;

export function postPhotoAlt(post: PostContent) {
  if (post.imageAltText) return post.imageAltText;
  return [`Photo by @${post.author.handle}`, post.species, post.location]
    .filter(Boolean)
    .join(" · ");
}

/** A replaced photo keeps its path, so the version makes the owner's browser load the new one. */
export function postImageUrl(post: Post) {
  if (!post.imageUrl) return null;
  return post.isOwner ? `${post.imageUrl}?v=${post.version}` : post.imageUrl;
}

export const getPost = (id: number, signal: AbortSignal) =>
  apiFetch<Post>(`/api/posts/${id}`, { signal });

export interface PostDraft {
  text: string;
  visibility: VisibilityLevel | "";
  species: string;
  weight: string;
  location: string;
  eventDate: string;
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

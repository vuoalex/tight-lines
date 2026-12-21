import { apiFetch, submitForm } from "./client";
import type { Relationship } from "./social";

/** Mirrors `TightLines.Core.Enums.VisibilityLevel`, sent as names by the API. */
export type VisibilityLevel = "Private" | "Friends" | "Followers" | "Public";

/** When `isRestricted` is true, `bio`, `createdAt` and `profileVisibility` are null. */
export interface Profile {
  id: number;
  handle: string;
  displayName: string;
  avatarUrl: string | null;
  isOwner: boolean;
  isRestricted: boolean;
  bio: string | null;
  createdAt: string | null;
  profileVisibility: VisibilityLevel | null;
  relationship: Relationship | null;
}

export interface UpdateProfilePayload {
  displayName: string;
  bio: string | null;
  profileVisibility: VisibilityLevel;
}

export const getProfile = (handle: string, signal?: AbortSignal) =>
  apiFetch<Profile>(`/api/profiles/${encodeURIComponent(handle)}`, { signal });

export function uploadAvatar(image: File, signal: AbortSignal) {
  const body = new FormData();
  body.set("image", image);
  return submitForm<void>("/api/profiles/me/avatar", "PUT", body, signal);
}

export const removeAvatar = (signal: AbortSignal) =>
  apiFetch<void>("/api/profiles/me/avatar", { method: "DELETE", signal });

export const updateMyProfile = (payload: UpdateProfilePayload) =>
  apiFetch<Profile>("/api/profiles/me", { method: "PUT", body: JSON.stringify(payload) });

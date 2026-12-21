import { apiFetch } from "./client";

export interface SocialUser {
  id: number;
  handle: string;
  displayName: string;
}

export interface Relationship {
  isFollowing: boolean;
  canFollow: boolean;
  friendshipState: "None" | "IncomingPending" | "OutgoingPending" | "Friends";
}

export interface FriendRequests {
  incoming: SocialUser[];
  outgoing: SocialUser[];
}

export const follow = (id: number) => apiFetch<void>(`/api/follows/${id}`, { method: "POST" });
export const unfollow = (id: number) => apiFetch<void>(`/api/follows/${id}`, { method: "DELETE" });

export const getRequests = () => apiFetch<FriendRequests>("/api/friends/requests");
export const requestFriend = (id: number) =>
  apiFetch<void>(`/api/friends/${id}`, { method: "POST" });
export const acceptFriend = (id: number) => apiFetch<void>(`/api/friends/${id}`, { method: "PUT" });
export const removeFriendship = (id: number, action: "cancel" | "decline" | "unfriend") =>
  apiFetch<void>(`/api/friends/${id}?action=${action}`, { method: "DELETE" });

export const getBlocks = () => apiFetch<SocialUser[]>("/api/blocks");
export const block = (id: number) => apiFetch<void>(`/api/blocks/${id}`, { method: "POST" });
export const blockByHandle = (handle: string) =>
  apiFetch<void>("/api/blocks", { method: "POST", body: JSON.stringify({ handle }) });
export const unblock = (id: number) => apiFetch<void>(`/api/blocks/${id}`, { method: "DELETE" });

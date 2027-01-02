import { apiFetch } from "./client";
import type { Explanation, Reason } from "./moderation";
import type { OwnPost, PostContent } from "./posts";
import type { SocialUser } from "./social";

interface ModerationState {
  isBanned: boolean;
  moderationStatus: "Active" | "AutoHidden" | "Removed";
}

interface AdminComment extends ModerationState {
  id: number;
  postId: number;
  author: SocialUser;
  createdAt: string;
  text: string;
}

export interface AdminPost extends PostContent, ModerationState {
  version: number;
  imageReviewStatus: OwnPost["imageReviewStatus"];
}

export interface ReportGroup extends ModerationState {
  kind: "posts" | "comments";
  id: number;
  handle: string;
  openCount: number;
  oldest: string;
}

export interface ReportDetails {
  target: AdminPost | AdminComment;
  items: (Explanation & { createdAt: string })[];
}

type Reversal = "ReturnToReview" | "Restore" | "Unban";

export interface HistoryEntry {
  id: number;
  createdAt: string;
  admin: SocialUser;
  kind: "ApprovePhoto" | "RejectPhoto" | "Remove" | "Dismiss" | "Ban" | "Reopen" | Reversal;
  targetType: "Post" | "Comment" | "User";
  targetId: number;
  reason: Reason | null;
  note: string | null;
  version: number | null;
  reversesActionId: number | null;
  reversal: Reversal | null;
}

export type QueueItem = AdminPost | ReportGroup | HistoryEntry;
export type Queue = "images/pending" | "reports" | "history";

export function getQueue(queue: Queue, cursor: string | null, signal: AbortSignal) {
  const query = cursor ? `?cursor=${encodeURIComponent(cursor)}` : "";
  return apiFetch<{ items: QueueItem[]; nextCursor: string | null }>(
    `/api/admin/${queue}${query}`,
    { signal },
  );
}

export const getReports = (group: ReportGroup, signal: AbortSignal) =>
  apiFetch<ReportDetails>(`/api/admin/reports/${group.kind}/${group.id}`, { signal });

// Use the version the moderator saw when opening the dialog.
function decision(path: string, version?: number) {
  return (explanation: Explanation | undefined, signal: AbortSignal) =>
    apiFetch<void>(`/api/admin/${path}`, {
      method: "POST",
      body:
        version !== undefined || explanation
          ? JSON.stringify({ version, ...explanation })
          : undefined,
      signal,
    });
}

export const reviewPhoto = (post: AdminPost, action: "approve" | "reject" | "remove") =>
  decision(`images/${post.id}/${action}`, post.version);

export function resolveReports(
  target: ReportDetails["target"],
  action: "dismiss" | "remove" | "ban",
) {
  return "version" in target
    ? decision(`reports/posts/${target.id}/${action}`, target.version)
    : decision(`reports/comments/${target.id}/${action}`);
}

export function reverseAction(entry: HistoryEntry, action: Reversal) {
  const routes = { ReturnToReview: "return-to-review", Restore: "restore", Unban: "unban" };
  return decision(
    `history/${entry.id}/${routes[action]}`,
    action === "ReturnToReview" ? (entry.version ?? undefined) : undefined,
  );
}

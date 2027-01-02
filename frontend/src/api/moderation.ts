import { apiFetch } from "./client";

export const reasonLabels = {
  Spam: "Spam or advertising",
  Harassment: "Harassment or bullying",
  Inappropriate: "Inappropriate content",
  Misleading: "Misleading content",
  Unrelated: "Unrelated to fishing or outdoor activities",
  Other: "Other",
};

export type Reason = keyof typeof reasonLabels;
export interface Explanation {
  reason: Reason;
  note: string | null;
}

export function reportContent(
  postId: number,
  commentId: number | undefined,
  explanation: Explanation,
  signal: AbortSignal,
) {
  const comment = commentId === undefined ? "" : `/comments/${commentId}`;
  return apiFetch<void>(`/api/posts/${postId}${comment}/reports`, {
    method: "POST",
    body: JSON.stringify(explanation),
    signal,
  });
}

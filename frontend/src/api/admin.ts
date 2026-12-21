import { apiFetch } from "./client";

/** Server-side Admin role check; resolves on 204, throws `ApiError` (401/403) otherwise. */
export const pingAdmin = () => apiFetch<void>("/api/admin/ping");

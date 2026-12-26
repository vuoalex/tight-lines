/** Error thrown for any non-2xx response (or network failure, `status: 0`). */
export class ApiError extends Error {
  readonly status: number;
  readonly title: string;
  readonly detail?: string;
  /** Field errors keyed by camelCase field name; `''` holds form-level errors. */
  readonly fieldErrors: Record<string, string[]>;

  constructor(
    status: number,
    title: string,
    detail?: string,
    fieldErrors: Record<string, string[]> = {},
  ) {
    super(detail ?? title);
    this.name = "ApiError";
    this.status = status;
    this.title = title;
    this.detail = detail;
    this.fieldErrors = fieldErrors;
  }
}

interface ProblemDetails {
  title?: string;
  detail?: string;
  errors?: Record<string, string[]>;
}

// Requests where a 401 is an expected answer, not an expired session.
const UNAUTHORIZED_EXEMPT_PATHS = ["/api/auth/me", "/api/auth/login"];

let unauthorizedHandler: (() => void) | null = null;

/**
 * Registers what happens when the session expires mid-use (any unexpected 401).
 * Lives here as a hook so this module never imports the store or router.
 */
export function setUnauthorizedHandler(handler: () => void) {
  unauthorizedHandler = handler;
}

let changeHandler: (() => void) | null = null;

/** Registers what happens after a successful write, such as a follow or an edited post. */
export function setChangeHandler(handler: () => void) {
  changeHandler = handler;
}

/** `Handle` / `handle` → `handle`, so server validation and Identity errors share one key. */
function normalizeKey(key: string): string {
  return key.charAt(0).toLowerCase() + key.slice(1);
}

function normalizeFieldErrors(errors: Record<string, string[]> | undefined) {
  const result: Record<string, string[]> = {};
  for (const [key, messages] of Object.entries(errors ?? {})) {
    const normalized = normalizeKey(key);
    result[normalized] = [...(result[normalized] ?? []), ...messages];
  }
  return result;
}

async function toApiError(response: Response): Promise<ApiError> {
  let problem: ProblemDetails = {};
  if (response.headers.get("Content-Type")?.includes("json")) {
    try {
      problem = (await response.json()) as ProblemDetails;
    } catch {
      // Malformed body: fall back to the generic title below.
    }
  }

  return new ApiError(
    response.status,
    problem.title ?? `Request failed (${response.status})`,
    problem.detail,
    normalizeFieldErrors(problem.errors),
  );
}

/**
 * Thin fetch wrapper. Always call relative `/api/...` paths so requests stay same-origin
 * (Vite proxy in dev, ASP.NET Core serving the SPA in production) and the auth cookie is sent.
 * Set `keepLists` for likes and comments. They update the affected post, so saved lists stay valid.
 */
export async function apiFetch<T>(
  path: `/api/${string}`,
  init: RequestInit = {},
  { keepLists = false } = {},
): Promise<T> {
  const headers = new Headers(init.headers);
  headers.set("Accept", "application/json");
  if (init.body && !(init.body instanceof FormData) && !headers.has("Content-Type")) {
    headers.set("Content-Type", "application/json");
  }

  let response: Response;
  try {
    response = await fetch(path, { ...init, headers, credentials: "same-origin" });
  } catch {
    throw new ApiError(0, "Could not reach the server. Check your connection and try again.");
  }

  if (!response.ok) {
    if (
      response.status === 401 &&
      !init.signal?.aborted &&
      !UNAUTHORIZED_EXEMPT_PATHS.includes(path)
    ) {
      unauthorizedHandler?.();
    }
    throw await toApiError(response);
  }

  if (init.method && init.method !== "GET" && !keepLists) changeHandler?.();

  if (response.status === 204) {
    return undefined as T;
  }
  return (await response.json()) as T;
}

// Get a token for the current session immediately before each multipart write.
export async function submitForm<T>(
  path: `/api/${string}`,
  method: "POST" | "PUT",
  body: FormData,
  signal: AbortSignal,
) {
  const { requestToken } = await apiFetch<{ requestToken: string }>("/api/auth/antiforgery", {
    signal,
  });
  return apiFetch<T>(path, { method, body, signal, headers: { "X-CSRF-TOKEN": requestToken } });
}

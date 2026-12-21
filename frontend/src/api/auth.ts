import { apiFetch } from "./client";

export interface CurrentUser {
  id: number;
  handle: string;
  displayName: string;
  email: string;
  roles: string[];
}

export interface RegisterPayload {
  handle: string;
  email: string;
  password: string;
}

export interface LoginPayload {
  email: string;
  password: string;
  rememberMe: boolean;
}

const post = (body?: unknown): RequestInit => ({
  method: "POST",
  body: body === undefined ? undefined : JSON.stringify(body),
});

export const getMe = () => apiFetch<CurrentUser>("/api/auth/me");

export const register = (payload: RegisterPayload) =>
  apiFetch<CurrentUser>("/api/auth/register", post(payload));

export const login = (payload: LoginPayload) =>
  apiFetch<CurrentUser>("/api/auth/login", post(payload));

export const logout = () => apiFetch<void>("/api/auth/logout", post());

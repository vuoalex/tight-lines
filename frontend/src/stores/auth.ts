import { computed, ref, watch } from "vue";
import { defineStore } from "pinia";
import * as authApi from "@/api/auth";
import type { CurrentUser, LoginPayload, RegisterPayload } from "@/api/auth";
import { ApiError } from "@/api/client";
import { getProfile } from "@/api/profiles";

export type { CurrentUser } from "@/api/auth";

export const useAuthStore = defineStore("auth", () => {
  const user = ref<CurrentUser | null>(null);
  const initialized = ref(false);
  const loading = ref(false);

  const isAuthenticated = computed(() => user.value !== null);
  const isAdmin = computed(() => user.value?.roles.includes("Admin") ?? false);
  const avatarUrl = ref<string | null>(null);

  // The session has no avatar URL. Never hold up navigation for a profile photo.
  let avatarRequest: AbortController | undefined;
  function setAvatar(url: string | null) {
    avatarRequest?.abort();
    avatarUrl.value = url;
  }

  watch(user, async (member) => {
    setAvatar(null);
    if (!member) return;
    avatarRequest = new AbortController();
    const { signal } = avatarRequest;
    try {
      const profile = await getProfile(member.handle, signal);
      if (!signal.aborted) avatarUrl.value = profile.avatarUrl;
    } catch {
      // UserAvatar displays its fallback when the profile is unavailable.
    }
  });

  let initPromise: Promise<void> | null = null;

  /** Restores the session once on boot. Never throws: guards must not hang if the API is down. */
  function init(): Promise<void> {
    if (initialized.value) return Promise.resolve();

    initPromise ??= (async () => {
      try {
        user.value = await authApi.getMe();
      } catch (error) {
        user.value = null;
        // 401 is the normal answer for guests; anything else means the API is unhealthy.
        if (!(error instanceof ApiError && error.status === 401)) {
          console.warn("Could not restore the session; continuing as guest.", error);
        }
      } finally {
        initialized.value = true;
        initPromise = null;
      }
    })();

    return initPromise;
  }

  async function register(payload: RegisterPayload) {
    loading.value = true;
    try {
      user.value = await authApi.register(payload);
    } finally {
      loading.value = false;
    }
  }

  async function login(payload: LoginPayload) {
    loading.value = true;
    try {
      user.value = await authApi.login(payload);
    } finally {
      loading.value = false;
    }
  }

  /** Always ends the local session, even if the request fails. */
  async function logout() {
    try {
      await authApi.logout();
    } catch (error) {
      console.warn("Logout request failed; clearing the local session anyway.", error);
    } finally {
      user.value = null;
    }
  }

  function clearSession() {
    user.value = null;
  }

  /** Keeps the navbar in sync after the profile is saved, without another /me call. */
  function setDisplayName(displayName: string) {
    if (user.value) user.value = { ...user.value, displayName };
  }

  return {
    user,
    initialized,
    loading,
    isAuthenticated,
    isAdmin,
    avatarUrl,
    setAvatar,
    init,
    register,
    login,
    logout,
    clearSession,
    setDisplayName,
  };
});

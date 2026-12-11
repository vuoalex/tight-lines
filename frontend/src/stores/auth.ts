import { computed, ref } from 'vue'
import { defineStore } from 'pinia'

export interface CurrentUser {
  id: number
  handle: string
  displayName: string
}

// Shell only: login/logout/session restore are added with the auth feature.
export const useAuthStore = defineStore('auth', () => {
  const user = ref<CurrentUser | null>(null)
  const isAuthenticated = computed(() => user.value !== null)

  function clear() {
    user.value = null
  }

  return { user, isAuthenticated, clear }
})

<script setup lang="ts">
import { RouterLink, useRoute, useRouter } from "vue-router";
import { Fish, LogOut } from "lucide-vue-next";
import { useAuthStore } from "@/stores/auth";

const auth = useAuthStore();
const route = useRoute();
const router = useRouter();

async function onLogout() {
  await auth.logout();
  if (route.meta.requiresAuth || route.meta.requiresAdmin) {
    await router.replace({ name: "gallery" });
  }
}
</script>

<template>
  <header class="site-header">
    <nav class="nav" aria-label="Main">
      <span class="brand"><Fish :size="22" aria-hidden="true" /> Tight Lines</span>
      <ul class="nav__links">
        <li><RouterLink :to="{ name: 'gallery' }">Gallery</RouterLink></li>

        <!-- Wait for the session check so guests don't see a flash of the wrong links. -->
        <template v-if="auth.initialized">
          <template v-if="auth.user">
            <li><RouterLink :to="{ name: 'feed' }">Feed</RouterLink></li>
            <li><RouterLink :to="{ name: 'new-post' }">New post</RouterLink></li>
            <li v-if="auth.isAdmin"><RouterLink :to="{ name: 'admin' }">Admin</RouterLink></li>
            <li><RouterLink :to="{ name: 'settings' }">Settings</RouterLink></li>
            <li>
              <RouterLink :to="{ name: 'profile', params: { handle: auth.user.handle } }">
                @{{ auth.user.handle }}
              </RouterLink>
            </li>
            <li>
              <button type="button" class="button button--ghost" @click="onLogout">
                <LogOut :size="18" aria-hidden="true" />
                Log out
              </button>
            </li>
          </template>
          <template v-else>
            <li><RouterLink :to="{ name: 'login' }">Log in</RouterLink></li>
            <li><RouterLink :to="{ name: 'register' }">Register</RouterLink></li>
          </template>
        </template>
      </ul>
    </nav>
  </header>
</template>

<style scoped>
.site-header {
  border-bottom: 1px solid var(--color-border);
}

.nav {
  display: flex;
  flex-wrap: wrap;
  gap: 1rem;
  align-items: center;
  justify-content: space-between;
  max-width: 60rem;
  margin: 0 auto;
  padding: 0.75rem 1rem;
}

.brand {
  display: inline-flex;
  gap: 0.5rem;
  align-items: center;
  font-weight: 700;
  font-size: 1.125rem;
}

.nav__links {
  display: flex;
  flex-wrap: wrap;
  gap: 1rem;
  align-items: center;
  margin: 0;
  padding: 0;
  list-style: none;
}

.nav__links a[aria-current="page"] {
  font-weight: 700;
}
</style>

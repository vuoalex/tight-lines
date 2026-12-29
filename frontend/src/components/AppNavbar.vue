<script setup lang="ts">
import { RouterLink } from "vue-router";
import { House, Images, Plus } from "lucide-vue-next";
import mark from "@/assets/branding/tight-lines-mark.svg?no-inline";
import wordmark from "@/assets/branding/tight-lines-wordmark.svg";
import { useAuthStore } from "@/stores/auth";
import AccountMenu from "./AccountMenu.vue";

const auth = useAuthStore();
</script>

<template>
  <header class="site-header">
    <nav class="nav" aria-label="Main">
      <RouterLink class="home" :to="{ name: auth.isAuthenticated ? 'feed' : 'gallery' }">
        <picture>
          <source media="(min-width: 48rem)" :srcset="wordmark" />
          <img class="brand" :src="mark" alt="Tight Lines home" />
        </picture>
      </RouterLink>
      <div class="destinations" :class="{ 'destinations--member': auth.user }">
        <RouterLink :to="{ name: 'gallery' }"><Images aria-hidden="true" />Gallery</RouterLink>
        <template v-if="auth.user">
          <RouterLink class="mobile-create" :to="{ name: 'new-post' }">
            <Plus aria-hidden="true" />New post
          </RouterLink>
          <RouterLink :to="{ name: 'feed' }"><House aria-hidden="true" />Feed</RouterLink>
        </template>
      </div>
      <div v-if="auth.initialized" class="actions">
        <template v-if="auth.user">
          <RouterLink class="button desktop-create" :to="{ name: 'new-post' }">
            <Plus :size="19" aria-hidden="true" />New post
          </RouterLink>
          <AccountMenu :key="auth.user.id" :user="auth.user" />
        </template>
        <template v-else>
          <RouterLink class="login" :to="{ name: 'login' }">Log in</RouterLink>
          <RouterLink class="button" :to="{ name: 'register' }">Sign up</RouterLink>
        </template>
      </div>
    </nav>
  </header>
</template>

<style scoped>
.site-header {
  position: sticky;
  top: 0;
  z-index: 5;
  background: var(--color-surface);
  border-bottom: 1px solid var(--color-divider);
}
.nav {
  display: grid;
  grid-template-columns: 1fr auto 1fr;
  align-items: center;
  min-height: var(--header-height);
  max-width: 95rem;
  margin: auto;
  padding-inline: clamp(1rem, 3.5vw, 4rem);
  font-weight: 700;
}
.home {
  justify-self: start;
}
.brand {
  display: block;
  height: 2.75rem;
  width: auto;
}
.actions,
.destinations,
.destinations a,
.login {
  display: flex;
  align-items: center;
}
.actions {
  justify-self: end;
  gap: 1.25rem;
}
.destinations {
  gap: 1.5rem;
  align-self: stretch;
}
.destinations a,
.login {
  gap: 0.5rem;
  text-decoration: none;
  min-height: 2.75rem;
}
.destinations a {
  position: relative;
  height: 100%;
  padding: 0 1rem;
  color: var(--color-muted);
}
.destinations svg {
  width: 1.375rem;
}
.destinations a:hover,
.destinations a[aria-current] {
  color: var(--color-accent);
}
.destinations a[aria-current] {
  font-weight: 800;
}
.destinations a[aria-current]::after {
  content: "";
  position: absolute;
  inset: auto 0 -1px;
  height: 3px;
  background: var(--color-highlight);
}
.destinations a:focus-visible {
  outline-offset: -4px;
}
.login:hover {
  text-decoration: underline;
}
.destinations .mobile-create {
  display: none;
}
@media (width < 48rem) {
  .nav {
    display: flex;
    justify-content: space-between;
    font-size: 0.875rem;
    padding-inline: 0.875rem;
    gap: 0.5rem;
    flex-wrap: wrap;
  }
  .actions {
    gap: 0.875rem;
  }
  .actions .button {
    padding-inline: 0.875rem;
  }
  .desktop-create,
  .destinations:not(.destinations--member) svg {
    display: none;
  }
  .destinations a {
    padding: 0;
  }
  .destinations--member {
    position: fixed;
    inset: auto 0 0;
    justify-content: space-around;
    gap: 0;
    background: var(--color-surface);
    border-top: 1px solid var(--color-divider);
    padding-bottom: env(safe-area-inset-bottom);
  }
  .destinations--member a {
    flex: 1;
    flex-direction: column;
    justify-content: center;
    font-size: 0.8125rem;
    gap: 0.125rem;
    min-height: 4.25rem;
  }
  .destinations--member a[aria-current]::after {
    inset: -1px 25% auto;
  }
  .destinations .mobile-create {
    display: flex;
    color: var(--color-accent);
  }
  .mobile-create svg {
    background: var(--color-accent);
    color: white;
    width: 2.25rem;
    height: 2.25rem;
    padding: 0.375rem;
    border-radius: 50%;
  }
}
</style>

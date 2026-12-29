<script setup lang="ts">
import { computed, useTemplateRef } from "vue";
import { RouterView, useRoute } from "vue-router";
import AppNavbar from "@/components/AppNavbar.vue";
import { useAuthStore } from "@/stores/auth";
import { listVisits, pageStatus } from "@/router";

const auth = useAuthStore();
const route = useRoute();
const main = useTemplateRef("main");

// Discard viewer-specific forms, previews and pending requests on navigation or account changes.
const viewKey = computed(() =>
  route.meta.requiresAuth || route.name === "post"
    ? `${route.path}:${auth.user?.id}:${listVisits.value}`
    : listVisits.value,
);
</script>

<template>
  <!-- Only move focus. Adding #main to the address would create another history entry. -->
  <a class="skip-link" href="#main" @click.prevent="main?.focus()">Skip to content</a>
  <AppNavbar />
  <main id="main" ref="main" tabindex="-1">
    <p class="page-status" role="status">{{ pageStatus }}</p>
    <RouterView v-if="!route.meta.requiresAuth || auth.user" :key="viewKey" />
  </main>
</template>

<style scoped>
.page-status {
  margin: 0;
}
.page-status:not(:empty) {
  margin: 1rem auto;
  max-width: 28rem;
  padding: 0.5rem 1rem;
  border-left: 3px solid var(--color-accent);
  background: var(--color-sage);
}
</style>

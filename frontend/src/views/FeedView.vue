<script setup lang="ts">
import { RouterLink } from "vue-router";
import PostList from "@/components/PostList.vue";
import { useAuthStore } from "@/stores/auth";

// App.vue recreates this view when the signed-in member changes.
const viewer = useAuthStore().user;
</script>

<template>
  <div class="page feed">
    <h1>Your feed</h1>
    <PostList list="/api/feed" :heading-level="2">
      <template #empty>
        <p>Your feed is empty. Follow people or add friends to see their catches here.</p>
        <div class="social-actions">
          <RouterLink class="button" :to="{ name: 'gallery' }">Browse the gallery</RouterLink>
          <RouterLink
            v-if="viewer"
            class="button button--ghost"
            :to="{ name: 'profile', params: { handle: viewer.handle } }"
          >
            View your catches
          </RouterLink>
        </div>
      </template>
    </PostList>
  </div>
</template>

<style scoped>
.feed {
  max-width: 36rem;
}
</style>

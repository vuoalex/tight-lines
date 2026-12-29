<script setup lang="ts">
import { RouterLink } from "vue-router";
import { UsersRound } from "lucide-vue-next";
import PostList from "@/components/PostList.vue";
import { useAuthStore } from "@/stores/auth";

// App.vue recreates this view when the signed-in member changes.
const viewer = useAuthStore().user;
</script>

<template>
  <div class="page page--wide">
    <h1>Your feed</h1>
    <PostList list="/api/feed" :heading-level="2">
      <template #empty>
        <div class="empty-state surface">
          <UsersRound :size="44" aria-hidden="true" />
          <h2>Your feed is empty</h2>
          <p>Follow anglers or add friends to see their posts here.</p>
          <div class="social-actions">
            <RouterLink class="button" :to="{ name: 'gallery' }">Browse the gallery</RouterLink>
            <RouterLink
              v-if="viewer"
              class="button button--ghost"
              :to="{ name: 'profile', params: { handle: viewer.handle } }"
            >
              View your posts
            </RouterLink>
          </div>
        </div></template
      >
    </PostList>
  </div>
</template>

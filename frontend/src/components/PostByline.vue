<script setup lang="ts">
import { RouterLink } from "vue-router";
import type { PostAuthor } from "@/api/posts";
import RelativeTime from "@/components/RelativeTime.vue";
import AuthorAvatar from "@/components/AuthorAvatar.vue";

// Comments use the same byline as posts.
defineProps<{
  post: { author: PostAuthor; createdAt: string; updatedAt?: string | null };
  postId?: number;
}>();
</script>

<template>
  <div class="byline">
    <AuthorAvatar :author="post.author" :size="40" />
    <div>
      <RouterLink class="author" :to="{ name: 'profile', params: { handle: post.author.handle } }">
        <strong>{{ post.author.displayName }}</strong> @{{ post.author.handle }}
      </RouterLink>
      <div class="metadata">
        <RelativeTime :datetime="post.createdAt" :post-id="postId" />
        <span v-if="post.updatedAt"> · Edited</span>
        <slot />
      </div>
    </div>
  </div>
</template>

<style scoped>
.byline {
  display: flex;
  gap: 0.625rem;
  align-items: center;
}

.author {
  position: relative;
  z-index: 1;
  color: var(--color-muted);
  font-size: 0.9375rem;
  text-decoration: none;
}
strong {
  color: var(--color-text);
  font-size: 1rem;
  font-weight: 800;
}
.author:hover {
  text-decoration: underline;
}
.metadata {
  color: var(--color-muted);
  font-size: 0.875rem;
}
</style>

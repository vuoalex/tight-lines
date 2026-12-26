<script setup lang="ts">
import { RouterLink } from "vue-router";
import type { PostAuthor } from "@/api/posts";
import UserAvatar from "@/components/UserAvatar.vue";

// Comments use the same byline as posts.
defineProps<{ post: { author: PostAuthor; createdAt: string; updatedAt?: string | null } }>();

const dateTime = new Intl.DateTimeFormat("en", { dateStyle: "long", timeStyle: "short" });
</script>

<template>
  <div class="byline">
    <UserAvatar :size="40" :src="post.author.avatarUrl" />
    <div>
      <RouterLink :to="{ name: 'profile', params: { handle: post.author.handle } }">
        <strong>{{ post.author.displayName }}</strong> @{{ post.author.handle }}
      </RouterLink>
      <div class="metadata">
        <time :datetime="post.createdAt">{{ dateTime.format(new Date(post.createdAt)) }}</time>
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

.metadata {
  color: var(--color-muted);
  font-size: 0.875rem;
}
</style>

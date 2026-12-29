<script setup lang="ts">
import { RouterLink } from "vue-router";
import type { PostAuthor } from "@/api/posts";
import UserAvatar from "@/components/UserAvatar.vue";

defineProps<{ author: PostAuthor; size: number }>();
</script>

<template>
  <!-- The adjacent author link already provides a keyboard stop. -->
  <RouterLink
    :to="{ name: 'profile', params: { handle: author.handle } }"
    :aria-label="`View @${author.handle}'s profile`"
    tabindex="-1"
  >
    <UserAvatar :src="author.avatarUrl" :size="size" />
  </RouterLink>
</template>

<style scoped>
a {
  position: relative;
  z-index: 1;
  display: flex;
  border-radius: 50%;
}
</style>

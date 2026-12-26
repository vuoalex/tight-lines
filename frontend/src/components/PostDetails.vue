<script setup lang="ts">
import type { Post } from "@/api/posts";

defineProps<{ post: Post }>();
</script>

<template>
  <dl v-if="post.eventDate || post.location || post.species || post.weight">
    <div v-if="post.eventDate">
      <dt>Date</dt>
      <dd>
        <time :datetime="post.eventDate">{{ post.eventDate }}</time>
      </dd>
    </div>
    <div v-if="post.location">
      <dt>Location</dt>
      <dd>{{ post.location }}</dd>
    </div>
    <div v-if="post.species">
      <dt>Species</dt>
      <dd>{{ post.species }}</dd>
    </div>
    <div v-if="post.weight">
      <dt>Weight</dt>
      <dd>{{ post.weight }} kg</dd>
    </div>
  </dl>
</template>

<style scoped>
dl {
  display: grid;
  gap: 1rem;
  grid-template-columns: repeat(auto-fit, minmax(min(12rem, 100%), 1fr));
}

dt {
  color: var(--color-muted);
  font-size: 0.875rem;
}

dd {
  margin: 0;
  font-weight: 600;
  overflow-wrap: anywhere;
}
</style>

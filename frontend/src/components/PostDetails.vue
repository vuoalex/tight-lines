<script setup lang="ts">
import type { PostContent } from "@/api/posts";

defineProps<{ post: PostContent }>();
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
  gap: 0.75rem 1.5rem;
  background: var(--color-page);
  padding: 0.875rem 1rem;
  grid-template-columns: repeat(auto-fit, minmax(min(7rem, 100%), 1fr));
}

dt {
  color: var(--color-muted);
  font-size: 0.875rem;
}

dd {
  margin: 0;
  font-weight: 700;
  overflow-wrap: anywhere;
}
</style>

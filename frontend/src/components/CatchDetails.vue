<script setup lang="ts">
import type { Post } from "@/api/posts";

defineProps<{ post: Post }>();
</script>

<template>
  <dl v-if="post.species || post.weight || post.location || post.catchDate">
    <div v-if="post.species">
      <dt>Species</dt>
      <dd>{{ post.species }}</dd>
    </div>
    <div v-if="post.weight">
      <dt>Weight</dt>
      <dd>{{ post.weight }} kg</dd>
    </div>
    <div v-if="post.catchDate">
      <dt>Catch date</dt>
      <dd>
        <time :datetime="post.catchDate">{{ post.catchDate }}</time>
      </dd>
    </div>
    <div v-if="post.location">
      <dt>Location</dt>
      <dd>{{ post.location }}</dd>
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
}
</style>
